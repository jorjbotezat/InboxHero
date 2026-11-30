namespace InboxHero.AnalyticsService.Features.Summaries.GetExecutiveSummary;

public sealed class GetExecutiveSummaryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/analytics/campaigns/{campaignId:guid}/executive-summary",
            async (Guid campaignId, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                await HandleAsync(campaignId, sender, tenantContext, cancellationToken))
            .Produces<CampaignExecutiveSummaryResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(InboxHeroPolicies.RequiresAnalystOrTenantOwner)
            .WithTags("Analytics")
            .WithName(nameof(GetExecutiveSummaryEndpoint))
            .WithSummary("Get campaign AI executive summary")
            .WithDescription("Returns the persisted AI executive summary and actionable insights for a campaign, or a NotGenerated status with live deterministic metrics.");
    }

    private static async Task<Results<Ok<CampaignExecutiveSummaryResponse>, NotFound>> HandleAsync(
        Guid campaignId,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var query = new GetExecutiveSummaryQuery(campaignId, tenantContext.TenantId);
        var result = await sender.Send(query, cancellationToken);

        return result is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(result);
    }
}

public sealed record CampaignExecutiveSummaryResponse(
    Guid CampaignId,
    Guid TenantId,
    ExecutiveSummaryStatus Status,
    ExecutiveVerdict? Verdict,
    string Headline,
    string Overview,
    IReadOnlyList<EngagementHighlightItem> Highlights,
    IReadOnlyList<string> LinkTakeaways,
    IReadOnlyList<ActionableRecommendationItem> Recommendations,
    ExecutiveSummaryMetricsItem Metrics,
    string? ModelId,
    string? FailureReason,
    DateTimeOffset? GeneratedAt,
    DateTimeOffset? UpdatedAt);

public sealed record ExecutiveSummaryMetricsItem(
    int TotalRecipients,
    long EmailsSent,
    long EmailsFailed,
    double DeliveryRatePercent,
    double BounceFailureRatePercent,
    long TotalOpens,
    long UniqueOpens,
    double OpenRatePercent,
    long TotalClicks,
    long UniqueClicks,
    double ClickThroughRatePercent,
    double ClickToOpenRatePercent,
    IReadOnlyList<LinkHeatmapDistributionItem> LinkDistribution);

public sealed record EngagementHighlightItem(
    string Title,
    string Detail,
    InsightSentiment Sentiment);

public sealed record LinkHeatmapDistributionItem(
    Guid LinkId,
    string OriginalUrl,
    long TotalClicks,
    long UniqueClicks,
    double ClickSharePercent,
    double LinkCtrPercent);

public sealed record ActionableRecommendationItem(
    string Title,
    string Action,
    string ExpectedImpact,
    RecommendationPriority Priority);
