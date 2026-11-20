using InboxHero.AnalyticsService.Features.Summaries.GetExecutiveSummary;
using InboxHero.AnalyticsService.Features.Summaries.GetLinkSummaries;

namespace InboxHero.AnalyticsService.Features.Summaries;

public sealed record CampaignLiveMetricsResponse(
    Guid CampaignId,
    Guid TenantId,
    long EmailsSent,
    long EmailsFailed,
    long EmailsOpened,
    long UniqueOpens,
    long TotalClicks,
    long UniqueClicks,
    bool IsCompleted,
    DateTimeOffset Timestamp,
    IReadOnlyList<LinkSummaryResponse> Links,
    CampaignExecutiveSummaryResponse? ExecutiveSummary = null);
