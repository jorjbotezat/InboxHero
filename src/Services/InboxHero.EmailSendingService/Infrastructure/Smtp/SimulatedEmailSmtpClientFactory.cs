namespace InboxHero.EmailSendingService.Infrastructure.Smtp;

public sealed class SimulatedEmailSmtpClientFactory(EmailSimulationSettings settings) : IEmailSmtpClientFactory
{
    public IEmailSmtpClient Create(int connectTimeoutMs) =>
        new SimulatedEmailSmtpClient(settings);
}
