using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace InboxHero.EmailSendingService.Infrastructure.Smtp;

public sealed class MailKitEmailSmtpClient(int connectTimeoutMs) : IEmailSmtpClient
{
    private readonly SmtpClient _client = new() { Timeout = connectTimeoutMs };

    public bool IsConnected => _client.IsConnected;

    public string DeliveryMode => "smtp";

    public Task ConnectAsync(string host, int port, SecureSocketOptions options, CancellationToken ct = default) =>
        _client.ConnectAsync(host, port, options, ct);

    public Task AuthenticateAsync(string username, string password, CancellationToken ct = default) =>
        _client.AuthenticateAsync(username, password, ct);

    public Task SendAsync(MimeMessage message, CancellationToken ct = default) =>
        _client.SendAsync(message, ct);

    public void Disconnect(bool quit) =>
        _client.Disconnect(quit);

    public void Dispose() =>
        _client.Dispose();
}

public sealed class MailKitEmailSmtpClientFactory : IEmailSmtpClientFactory
{
    public IEmailSmtpClient Create(int connectTimeoutMs) =>
        new MailKitEmailSmtpClient(connectTimeoutMs);
}
