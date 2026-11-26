using InboxHero.AnalyticsService.Features.Summaries.GetExecutiveSummary;

namespace InboxHero.AnalyticsService.Infrastructure.AI;

public sealed record CampaignMetricsInput(
    Guid CampaignId,
    Guid TenantId,
    string? CampaignName,
    string? Subject,
    string? FromName,
    string? SegmentName,
    DateTimeOffset? CampaignStartedAt,
    ExecutiveSummaryMetricsItem Metrics);
