namespace InboxHero.AnalyticsService.Infrastructure;

public interface ICampaignRecipientPersistenceQueue
{
    ValueTask EnqueueAsync(CampaignStartedDomainEvent campaignEvent, CancellationToken cancellationToken = default);
    IAsyncEnumerable<CampaignStartedDomainEvent> DequeueAllAsync(CancellationToken cancellationToken);
    void MarkCompleted(Guid tenantId, Guid campaignId);
}
