using Akka.Pattern;

using MailKit.Net.Smtp;
using MailKit.Security;

using MimeKit;
using MimeKit.Text;

using System.Net.Sockets;

namespace InboxHero.EmailSendingService.Actors;

public sealed partial class EmailSenderActor : ReceiveActor
{
    private readonly SmtpSettings _settings;
    private readonly TemplateFieldReplacer _templateReplacer;
    private readonly IEmailEventPublisher _eventPublisher;
    private readonly CircuitBreaker _breaker;
    private readonly ILoggingAdapter _log;
    private readonly CancellationTokenSource _cts = new();

    // One persistent SmtpClient per actor — safe because each actor is single-threaded.
    // EnsureConnectedAsync lazily connects and transparently reconnects after failures.
    private readonly SmtpClient _smtp = new();

    private sealed record SendCompleted(EmailSendResult? Result, IActorRef Coordinator);

    public EmailSenderActor(
        IOptions<SmtpSettings> settings,
        TemplateFieldReplacer templateReplacer,
        IEmailEventPublisher eventPublisher,
        CircuitBreaker breaker)
    {
        _log = Context.GetLogger();
        _settings = settings.Value;
        _templateReplacer = templateReplacer;
        _eventPublisher = eventPublisher;
        _breaker = breaker;

        Receive<SendEmail>(msg =>
        {
            var coordinator = Sender;
            ExecuteSendAsync(msg)
                .PipeTo(Self,
                    success: result => new SendCompleted(result, coordinator),
                    failure: ex => new SendCompleted(
                        new EmailSendResult(msg.CampaignId, msg.TenantId, msg.Contact.Id,
                            Success: false, $"Unexpected: {ex.Message}"),
                        coordinator));
        });

        Receive<SendCompleted>(msg =>
        {
            if (msg.Result is not null)
                msg.Coordinator.Tell(msg.Result);
        });
    }

    private async Task<EmailSendResult?> ExecuteSendAsync(SendEmail msg)
    {
        var ct = _cts.Token;

        try
        {
            await _eventPublisher.PublishEmailInProgressAsync(
                new EmailInProgressEvent(msg.CampaignId, msg.TenantId, msg.Contact.Id, DateTime.UtcNow),
                ct);

            var html = _templateReplacer.Render(msg.ParsedTemplate, msg.Contact, msg.CampaignId, msg.Links);

            // Thread the actor CTS and breaker timeout into a single linked token so that
            // either actor stop or breaker open cancels the SMTP call.
            await _breaker.WithCircuitBreaker(
                _cts.Token,
                async (actorToken, breakerToken) =>
                {
                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(actorToken, breakerToken);
                    await EnsureConnectedAsync(linked.Token);
                    await _smtp.SendAsync(BuildMimeMessage(msg, html), linked.Token);
                });

            await _eventPublisher.PublishEmailSentAsync(
                new EmailSentEvent(msg.CampaignId, msg.TenantId, msg.Contact.Id, DateTime.UtcNow),
                ct);

            _log.Debug("Email sent. ContactId={ContactId} CampaignId={CampaignId}", msg.Contact.Id, msg.CampaignId);

            return new EmailSendResult(msg.CampaignId, msg.TenantId, msg.Contact.Id, Success: true);
        }
        catch (OperationCanceledException)
        {
            // Only treat as graceful exit when the actor itself is stopping.
            // Cancellation from a circuit-breaker timeout or a linked token is not actor shutdown —
            // in that case we must reply to the coordinator so it doesn't hang indefinitely.
            if (_cts.IsCancellationRequested)
                return null;

            const string cancelReason = "Operation cancelled";
            _log.Warning("OperationCanceledException from external source. ContactId={ContactId} CampaignId={CampaignId}",
                msg.Contact.Id, msg.CampaignId);

            try
            {
                await _eventPublisher.PublishEmailFailedAsync(
                    new EmailFailedEvent(msg.CampaignId, msg.TenantId, msg.Contact.Id, cancelReason, DateTime.UtcNow));
            }
            catch (Exception kafkaEx)
            {
                _log.Warning(kafkaEx, "Failed to publish EmailFailedEvent for contact {ContactId}", msg.Contact.Id);
            }

            return new EmailSendResult(msg.CampaignId, msg.TenantId, msg.Contact.Id, Success: false, cancelReason);
        }
        catch (Exception ex) when (ex is SmtpCommandException
                                       or SmtpProtocolException
                                       or MailKit.ServiceNotConnectedException
                                       or SslHandshakeException
                                       or SocketException
                                       or OpenCircuitException)
        {
            var reason = SanitiseSmtpReason(ex.Message);
            _log.Warning("SMTP failure. ContactId={ContactId} CampaignId={CampaignId}: {Reason}",
                msg.Contact.Id, msg.CampaignId, reason);

            try
            {
                await _eventPublisher.PublishEmailFailedAsync(
                    new EmailFailedEvent(msg.CampaignId, msg.TenantId, msg.Contact.Id, reason, DateTime.UtcNow));
            }
            catch (Exception kafkaEx)
            {
                _log.Warning(kafkaEx, "Failed to publish EmailFailedEvent for contact {ContactId}", msg.Contact.Id);
            }

            return new EmailSendResult(msg.CampaignId, msg.TenantId, msg.Contact.Id, Success: false, reason);
        }
        catch (Exception ex)
        {
            // Unexpected failure (Kafka, Fluid, etc.) — log, publish best-effort, always return a result
            // so the coordinator count never hangs. Never rethrow.
            var reason = SanitiseSmtpReason(ex.Message);
            _log.Error(ex, "Unexpected failure. ContactId={ContactId} CampaignId={CampaignId}", msg.Contact.Id, msg.CampaignId);

            try
            {
                await _eventPublisher.PublishEmailFailedAsync(
                    new EmailFailedEvent(msg.CampaignId, msg.TenantId, msg.Contact.Id,
                        $"Unexpected: {reason}", DateTime.UtcNow));
            }
            catch (Exception kafkaEx)
            {
                _log.Warning(kafkaEx, "Failed to publish EmailFailedEvent for contact {ContactId}", msg.Contact.Id);
            }

            return new EmailSendResult(msg.CampaignId, msg.TenantId, msg.Contact.Id,
                Success: false, $"Unexpected: {reason}");
        }
    }

    // Lazy connect + transparent reconnect — no overhead when already connected.
    // Called inside the circuit breaker so connection failures count toward the failure threshold.
    private async Task EnsureConnectedAsync(CancellationToken ct)
    {
        if (_smtp.IsConnected) return;

        var socketOptions = _settings.Port == 465
            ? SecureSocketOptions.SslOnConnect
            : _settings.UseSsl
                ? SecureSocketOptions.StartTls
                : SecureSocketOptions.None;

        await _smtp.ConnectAsync(_settings.Host, _settings.Port, socketOptions, ct);

        if (!string.IsNullOrWhiteSpace(_settings.Username))
            await _smtp.AuthenticateAsync(_settings.Username, _settings.Password, ct);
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
        // Disconnect gracefully; ignore errors on shutdown (SMTP server may already be gone).
        try { if (_smtp.IsConnected) _smtp.Disconnect(quit: true); } catch { /* ignore */ }
        _smtp.Dispose();
        base.PostStop();
    }

    // Strip email addresses from SMTP bounce messages before they are stored in Kafka events or logs.
    // SMTP servers often echo the recipient address back in error text (e.g. "550 user@example.com not found").
    [GeneratedRegex(@"[a-zA-Z0-9._%+\-]+@[a-zA-Z0-9.\-]+\.[a-zA-Z]{2,}", RegexOptions.Compiled)]
    private static partial Regex EmailAddressPattern();

    private static string SanitiseSmtpReason(string reason) =>
        EmailAddressPattern().Replace(reason, "[redacted]");
}
