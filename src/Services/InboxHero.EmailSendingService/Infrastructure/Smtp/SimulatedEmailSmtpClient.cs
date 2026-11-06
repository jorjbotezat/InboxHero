using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace InboxHero.EmailSendingService.Infrastructure.Smtp;

public sealed class SimulatedEmailSmtpClient(EmailSimulationSettings settings) : IEmailSmtpClient
{
    private static readonly (SmtpErrorCode ErrorCode, SmtpStatusCode StatusCode, string ResponseText)[] BounceReasons =
    [
        (SmtpErrorCode.RecipientNotAccepted, SmtpStatusCode.MailboxUnavailable, "Simulated SMTP 550 5.1.1 Mailbox unavailable"),
        (SmtpErrorCode.MessageNotAccepted, SmtpStatusCode.TransactionFailed, "Simulated SMTP 554 5.7.1 Message rejected"),
        (SmtpErrorCode.RecipientNotAccepted, SmtpStatusCode.ExceededStorageAllocation, "Simulated SMTP 552 5.2.2 Mailbox full")
    ];

    private bool _isConnected;

    public bool IsConnected => _isConnected;

    public string DeliveryMode => "simulated";

    public Task ConnectAsync(string host, int port, SecureSocketOptions options, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        _isConnected = true;
        return Task.CompletedTask;
    }

    public Task AuthenticateAsync(string username, string password, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!_isConnected)
        {
            throw new MailKit.ServiceNotConnectedException("The SmtpClient is not connected.");
        }
        return Task.CompletedTask;
    }

    public async Task SendAsync(MimeMessage message, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!_isConnected)
        {
            throw new MailKit.ServiceNotConnectedException("The SmtpClient is not connected.");
        }

        if (settings.LatencyMs > 0)
        {
            await Task.Delay(settings.LatencyMs, ct);
        }

        var failureRate = Math.Clamp(settings.FailureRate, 0.0, 1.0);
        if (failureRate > 0 && Random.Shared.NextDouble() < failureRate)
        {
            var (errorCode, statusCode, responseText) = BounceReasons[Random.Shared.Next(BounceReasons.Length)];
            var mailbox = message.To.Mailboxes.FirstOrDefault() ?? new MailboxAddress(string.Empty, "bounce@simulated.local");
            throw new SmtpCommandException(errorCode, statusCode, mailbox, responseText);
        }
    }

    public void Disconnect(bool quit) => _isConnected = false;

    public void Dispose() => _isConnected = false;
}

public sealed class SimulatedEmailSmtpClientFactory(EmailSimulationSettings settings) : IEmailSmtpClientFactory
{
    public IEmailSmtpClient Create(int connectTimeoutMs) =>
        new SimulatedEmailSmtpClient(settings);
}
