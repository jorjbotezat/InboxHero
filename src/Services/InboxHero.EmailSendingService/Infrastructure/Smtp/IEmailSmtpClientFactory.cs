namespace InboxHero.EmailSendingService.Infrastructure.Smtp;

public interface IEmailSmtpClientFactory
{
    IEmailSmtpClient Create(int connectTimeoutMs);
}
