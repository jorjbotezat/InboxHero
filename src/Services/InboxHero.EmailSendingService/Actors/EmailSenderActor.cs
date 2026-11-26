using Akka.Pattern;

using MailKit.Net.Smtp;
using MailKit.Security;

using MimeKit;
using MimeKit.Text;

using System.Diagnostics;
using System.Net.Sockets;

namespace InboxHero.EmailSendingService.Actors;

public sealed partial class EmailSenderActor : ReceiveActor, IWithStash, IWithTimers
{
    private readonly SmtpSettings _settings;
    private readonly TemplateFieldReplacer _templateReplacer;
    private readonly IEmailEventPublisher _eventPublisher;
    private readonly CircuitBreaker _breaker;
    private readonly EmailSendingMetrics _metrics;
    private readonly IEmailSmtpClientFactory _smtpClientFactory;
    private readonly IEngagementSimulator? _engagementSimulator;
    private readonly ILoggingAdapter _log;
    private readonly CancellationTokenSource _cts = new();
    private IEmailSmtpClient? _smtp;

    public IStash Stash { get; set; } = null!;
    public ITimerScheduler Timers { get; set; } = null!;

    // Internal state transition messages
    private sealed class SmtpConnected
    {
        public static readonly SmtpConnected Instance = new();
        private SmtpConnected() { }
    }

    private sealed record SendCompleted(EmailSendResult? Result, IActorRef Coordinator);

    private sealed class RetryConnect
    {
        public static readonly RetryConnect Instance = new();
        private RetryConnect() { }
    }

    private const int ConnectRetryDelayMs = 5_000;

    public EmailSenderActor(
        IOptions<SmtpSettings> settings,
        TemplateFieldReplacer templateReplacer,
        IEmailEventPublisher eventPublisher,
        CircuitBreaker breaker,
        EmailSendingMetrics metrics,
        IEmailSmtpClientFactory smtpClientFactory,
        IEngagementSimulator? engagementSimulator = null)
    {
        _log = Context.GetLogger();
        _settings = settings.Value;
        _templateReplacer = templateReplacer;
        _eventPublisher = eventPublisher;
        _breaker = breaker;
        _metrics = metrics;
        _smtpClientFactory = smtpClientFactory;
        _engagementSimulator = engagementSimulator;

        BecomeDisconnected();
    }

    // ── State: Disconnected ─────────────────────────────────────────────────
    // No SMTP connection. On the first SendEmail, stash it and start ConnectAsync
    // exactly once, then transition to Connecting. Additional SendEmail messages
    // that arrive before ConnectAsync completes are handled by Connecting — they
    // stash without triggering a second ConnectAsync.
    private void BecomeDisconnected()
    {
        // Send QUIT before disposing — without it, Mailpit's side stays in TIME_WAIT
        // and accumulates zombie connections that prevent new greeting responses.
        // Synchronous Disconnect is fine here; it's a single-packet exchange.
        if (_smtp is not null)
        {
            try { _smtp.Disconnect(quit: true); } catch { /* already dead */ }
            try { _smtp.Dispose(); } catch { /* ignore */ }
        }
        _smtp = _smtpClientFactory.Create(_settings.ConnectTimeoutMs);

        Become(() =>
        {
            Receive<SendEmail>(_ =>
            {
                Stash.Stash();
                BecomeConnecting();

                ConnectAsync()
                    .PipeTo(Self,
                        success: () => SmtpConnected.Instance,
                        failure: ex =>
                        {
                            _log.Error(ex, "SMTP connection failed — will retry on next message");
                            return SmtpConnected.Instance; // triggers unstash so messages re-enter Disconnected
                        });
            });
        });
    }

    // ── State: Connecting ───────────────────────────────────────────────────
    // ConnectAsync is in-flight. Stash all incoming SendEmail messages.
    // On SmtpConnected (success or failure), check the connection:
    // - success → unstash all and transition to Connected
    // - failure → enter WaitingRetry, schedule RetryConnect after a delay to avoid
    //             a tight reconnect loop when the SMTP server is unavailable
    private void BecomeConnecting()
    {
        Become(() =>
        {
            Receive<SendEmail>(_ => Stash.Stash());

            Receive<SmtpConnected>(_ =>
            {
                if (_smtp?.IsConnected == true)
                {
                    Stash.UnstashAll();
                    BecomeConnected();
                }
                else
                {
                    _log.Warning("SMTP connection failed — retrying in {DelayMs}ms", ConnectRetryDelayMs);
                    Timers.StartSingleTimer("retry-connect", RetryConnect.Instance, TimeSpan.FromMilliseconds(ConnectRetryDelayMs));
                    BecomeWaitingRetry();
                }
            });
        });
    }

    // ── State: WaitingRetry ─────────────────────────────────────────────────
    // Connect failed. Stash any new SendEmail messages and wait for the scheduled
    // RetryConnect before re-entering Disconnected so the next connect attempt
    // is separated by at least ConnectRetryDelayMs.
    private void BecomeWaitingRetry()
    {
        Become(() =>
        {
            Receive<SendEmail>(_ => Stash.Stash());
            Receive<RetryConnect>(_ =>
            {
                Stash.UnstashAll();
                BecomeDisconnected();
            });
        });
    }

    // ── State: Connected ────────────────────────────────────────────────────
    // SMTP session is live. Accepts SendEmail directly — no reconnect overhead.
    // Transitions to Sending while the async SMTP call is in-flight.
    private void BecomeConnected()
    {
        Become(() =>
        {
            Receive<SendEmail>(msg =>
            {
                var coordinator = Sender;
                SendEmailAsync(msg)
                    .PipeTo(Self,
                        success: result => new SendCompleted(result, coordinator),
                        failure: ex => new SendCompleted(
                            new EmailSendResult(msg.CampaignId, msg.TenantId, msg.Contact.Id,
                                Success: false, $"Unexpected: {ex.Message}"),
                            coordinator));

                BecomeSending();
            });
        });
    }

    // ── State: Sending ──────────────────────────────────────────────────────
    // A send is in-flight. Stash any new SendEmail messages — MailKit's socket
    // does not support concurrent async operations on the same connection.
    // On completion, relay result and return to Connected (or Disconnected if
    // the server dropped the connection).
    private void BecomeSending()
    {
        Become(() =>
        {
            Receive<SendEmail>(_ => Stash.Stash());

            Receive<SendCompleted>(msg =>
            {
                if (msg.Result is not null)
                {
                    msg.Coordinator.Tell(msg.Result);
                }

                Stash.UnstashAll();

                if (_smtp?.IsConnected == true)
                {
                    BecomeConnected();
                }
                else
                {
                    BecomeDisconnected();
                }
            });
        });
    }

    // ── SMTP operations ─────────────────────────────────────────────────────

    private async Task ConnectAsync()
    {
        var socketOptions = (_settings.Port, _settings.UseSsl) switch
        {
            (465, _) => SecureSocketOptions.SslOnConnect,
            (_, true) => SecureSocketOptions.StartTls,
            _ => SecureSocketOptions.None
        };

        await _breaker.WithCircuitBreaker(
            _cts.Token,
            async (actorToken, breakerToken) =>
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(actorToken, breakerToken);
                await _smtp!.ConnectAsync(_settings.Host, _settings.Port, socketOptions, linked.Token);

                if (!string.IsNullOrWhiteSpace(_settings.Username))
                {
                    await _smtp.AuthenticateAsync(_settings.Username, _settings.Password!, linked.Token);
                }
            });

        _log.Info("SMTP connected to {Host}:{Port}", _settings.Host, _settings.Port);
    }

    private async Task<EmailSendResult?> SendEmailAsync(SendEmail msg)
    {
        var ct = _cts.Token;
        var start = Stopwatch.GetTimestamp();
        var mode = _smtp?.DeliveryMode ?? "smtp";

        try
        {
            var html = _templateReplacer.Render(msg.ParsedTemplate, msg.Contact, msg.CampaignId, msg.Links);

            var commandRejection = await _breaker.WithCircuitBreaker(
                _cts.Token,
                async (actorToken, breakerToken) =>
                {
                    try
                    {
                        using var linked = CancellationTokenSource.CreateLinkedTokenSource(actorToken, breakerToken);
                        await _smtp!.SendAsync(BuildMimeMessage(msg, html), linked.Token);
                        return (SmtpCommandException?)null;
                    }
                    catch (SmtpCommandException ex) when (ex.StatusCode != SmtpStatusCode.ServiceNotAvailable)
                    {
                        // Recipient or message rejections prove the SMTP server itself is responsive;
                        // do not trip the shared server-health circuit breaker.
                        return ex;
                    }
                });

            if (commandRejection is not null)
            {
                throw commandRejection;
            }

            var elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            _metrics.RecordSent(mode, elapsedMs);

            // Best-effort event publish — a Kafka outage must not mark the email as failed
            // since the SMTP send already succeeded.
            try
            {
                await _eventPublisher.PublishEmailSentAsync(
                    new EmailSentEvent(msg.CampaignId, msg.TenantId, msg.Contact.Id, DateTime.UtcNow),
                    ct);
            }
            catch (Exception kafkaEx)
            {
                _log.Warning(kafkaEx, "Failed to publish EmailSentEvent for contact {ContactId}", msg.Contact.Id);
            }

            if (_engagementSimulator is not null)
            {
                try
                {
                    await _engagementSimulator.SimulateEngagementAsync(msg, ct);
                }
                catch (Exception engagementEx)
                {
                    _log.Warning(engagementEx, "Failed to simulate engagement for contact {ContactId}", msg.Contact.Id);
                }
            }

            _log.Debug("Email sent. ContactId={ContactId} CampaignId={CampaignId}", msg.Contact.Id, msg.CampaignId);

            return new EmailSendResult(msg.CampaignId, msg.TenantId, msg.Contact.Id, Success: true);
        }
        catch (OperationCanceledException)
        {
            if (_cts.IsCancellationRequested)
            {
                return null;
            }

            var elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            _metrics.RecordFailed(mode, elapsedMs);

            const string cancelReason = "Operation cancelled";
            _log.Warning("OperationCanceledException from external source. ContactId={ContactId} CampaignId={CampaignId}",
                msg.Contact.Id, msg.CampaignId);

            await PublishFailedBestEffortAsync(msg, cancelReason);
            return new EmailSendResult(msg.CampaignId, msg.TenantId, msg.Contact.Id, Success: false, cancelReason);
        }
        catch (Exception ex) when (ex is SmtpCommandException
                                       or SmtpProtocolException
                                       or MailKit.ServiceNotConnectedException
                                       or SslHandshakeException
                                       or SocketException
                                       or OpenCircuitException)
        {
            var elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            _metrics.RecordFailed(mode, elapsedMs);

            var reason = SanitiseSmtpReason(ex.Message);
            _log.Warning("SMTP failure. ContactId={ContactId} CampaignId={CampaignId}: {Reason}",
                msg.Contact.Id, msg.CampaignId, reason);

            await PublishFailedBestEffortAsync(msg, reason);
            return new EmailSendResult(msg.CampaignId, msg.TenantId, msg.Contact.Id, Success: false, reason);
        }
        catch (Exception ex)
        {
            var elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            _metrics.RecordFailed(mode, elapsedMs);

            var reason = SanitiseSmtpReason(ex.Message);
            _log.Error(ex, "Unexpected failure. ContactId={ContactId} CampaignId={CampaignId}", msg.Contact.Id, msg.CampaignId);

            await PublishFailedBestEffortAsync(msg, $"Unexpected: {reason}");
            return new EmailSendResult(msg.CampaignId, msg.TenantId, msg.Contact.Id,
                Success: false, $"Unexpected: {reason}");
        }
    }

    private async Task PublishFailedBestEffortAsync(SendEmail msg, string reason)
    {
        try
        {
            await _eventPublisher.PublishEmailFailedAsync(
                new EmailFailedEvent(msg.CampaignId, msg.TenantId, msg.Contact.Id, reason, DateTime.UtcNow),
                _cts.Token);
        }
        catch (Exception kafkaEx)
        {
            _log.Warning(kafkaEx, "Failed to publish EmailFailedEvent for contact {ContactId}", msg.Contact.Id);
        }
    }

    private static MimeMessage BuildMimeMessage(SendEmail msg, string html)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(msg.FromName, msg.FromEmail));
        message.To.Add(new MailboxAddress(string.Empty, msg.Contact.Email));
        message.Subject = msg.Subject;
        message.Body = new TextPart(TextFormat.Html) { Text = html };
        return message;
    }

    protected override void PostStop()
    {
        _cts.Cancel();
        _cts.Dispose();
        if (_smtp is not null)
        {
            try { _smtp.Disconnect(quit: true); } catch { /* ignore */ }
            _smtp.Dispose();
        }
        base.PostStop();
    }

    [GeneratedRegex(@"[a-zA-Z0-9._%+\-]+@[a-zA-Z0-9.\-]+\.[a-zA-Z]{2,}", RegexOptions.Compiled)]
    private static partial Regex EmailAddressPattern();

    private static string SanitiseSmtpReason(string reason) =>
        EmailAddressPattern().Replace(reason, "[redacted]");
}
