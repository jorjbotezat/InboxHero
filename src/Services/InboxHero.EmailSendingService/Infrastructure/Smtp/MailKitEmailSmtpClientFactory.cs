namespace InboxHero.EmailSendingService.Infrastructure.Smtp;

public sealed class MailKitEmailSmtpClientFactory : IEmailSmtpClientFactory
{
    public IEmailSmtpClient Create(int connectTimeoutMs) =>
        new MailKitEmailSmtpClient(connectTimeoutMs);
}
