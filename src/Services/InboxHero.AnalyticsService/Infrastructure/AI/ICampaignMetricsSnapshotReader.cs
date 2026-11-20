using InboxHero.AnalyticsService.Features.Summaries.GetExecutiveSummary;

namespace InboxHero.AnalyticsService.Infrastructure.AI;

public interface ICampaignMetricsSnapshotReader
{
    Task<CampaignMetricsInput?> ReadAsync(Guid tenantId, Guid campaignId, CancellationToken cancellationToken);
}

public sealed record CampaignMetricsInput(
    Guid CampaignId,
    Guid TenantId,
    string? CampaignName,
    string? Subject,
    string? FromName,
    string? SegmentName,
    DateTimeOffset? CampaignStartedAt,
    ExecutiveSummaryMetricsItem Metrics);
