using InboxHero.AnalyticsService.Features.Summaries;

namespace InboxHero.AnalyticsService.Infrastructure;

public interface ICampaignMetricsBroadcaster
{
    void MarkDirty(Guid tenantId, Guid campaignId, bool isCompleted = false);

    Task<CampaignLiveMetricsResponse?> GetSnapshotAsync(
        Guid tenantId,
        Guid campaignId,
        CancellationToken cancellationToken);

    IAsyncEnumerable<CampaignLiveMetricsResponse> SubscribeCampaignAsync(
        Guid tenantId,
        Guid campaignId,
        CancellationToken cancellationToken);

    IAsyncEnumerable<CampaignLiveMetricsResponse> SubscribeTenantAsync(
        Guid tenantId,
        CancellationToken cancellationToken);
}
