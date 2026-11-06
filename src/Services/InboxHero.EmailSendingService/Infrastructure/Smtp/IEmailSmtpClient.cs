using MailKit.Security;
using MimeKit;

namespace InboxHero.EmailSendingService.Infrastructure.Smtp;

public interface IEmailSmtpClient : IDisposable
{
    bool IsConnected { get; }
    string DeliveryMode { get; }
    Task ConnectAsync(string host, int port, SecureSocketOptions options, CancellationToken ct = default);
    Task AuthenticateAsync(string username, string password, CancellationToken ct = default);
    Task SendAsync(MimeMessage message, CancellationToken ct = default);
    void Disconnect(bool quit);
}

public interface IEmailSmtpClientFactory
{
    IEmailSmtpClient Create(int connectTimeoutMs);
}
