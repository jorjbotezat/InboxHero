namespace InboxHero.AnalyticsService.Infrastructure.AI;

public interface ICampaignExecutiveSummaryQueue
{
    bool TryEnqueue(Guid tenantId, Guid campaignId);

    IAsyncEnumerable<(Guid TenantId, Guid CampaignId)> DequeueAllAsync(CancellationToken cancellationToken);

    void MarkCompleted(Guid tenantId, Guid campaignId);
}
