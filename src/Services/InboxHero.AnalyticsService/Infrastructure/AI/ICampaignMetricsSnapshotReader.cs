namespace InboxHero.AnalyticsService.Infrastructure.AI;

public interface ICampaignMetricsSnapshotReader
{
    Task<CampaignMetricsInput?> ReadAsync(Guid tenantId, Guid campaignId, CancellationToken cancellationToken);
}
