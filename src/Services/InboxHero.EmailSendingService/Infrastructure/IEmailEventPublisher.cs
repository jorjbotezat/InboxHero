namespace InboxHero.EmailSendingService.Infrastructure;

public interface IEmailEventPublisher
{
    Task PublishEmailInProgressAsync(EmailInProgressEvent evt, CancellationToken ct = default);
    Task PublishEmailSentAsync(EmailSentEvent evt, CancellationToken ct = default);
    Task PublishEmailFailedAsync(EmailFailedEvent evt, CancellationToken ct = default);
    Task PublishCampaignCompletedAsync(CampaignEmailsCompletedEvent evt, CancellationToken ct = default);
}
