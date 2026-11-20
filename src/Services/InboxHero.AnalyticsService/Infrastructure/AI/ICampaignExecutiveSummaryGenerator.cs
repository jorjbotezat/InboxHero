using InboxHero.AnalyticsService.Features.Summaries.GetExecutiveSummary;

namespace InboxHero.AnalyticsService.Infrastructure.AI;

public interface ICampaignExecutiveSummaryGenerator
{
    Task<ExecutiveSummaryGenerationOutcome> GenerateAsync(
        CampaignMetricsInput input,
        CancellationToken cancellationToken);
}

public sealed record ExecutiveSummaryGenerationOutcome(
    ExecutiveSummaryStatus Status,
    ExecutiveVerdict? Verdict,
    string Headline,
    string Overview,
    IReadOnlyList<EngagementHighlightItem> Highlights,
    IReadOnlyList<string> LinkTakeaways,
    IReadOnlyList<ActionableRecommendationItem> Recommendations,
    string? ModelId,
    string? FailureReason)
{
    public static ExecutiveSummaryGenerationOutcome Completed(
        ExecutiveVerdict verdict,
        string headline,
        string overview,
        IReadOnlyList<EngagementHighlightItem> highlights,
        IReadOnlyList<string> linkTakeaways,
        IReadOnlyList<ActionableRecommendationItem> recommendations,
        string? modelId) =>
        new(
            ExecutiveSummaryStatus.Completed,
            verdict,
            headline,
            overview,
            highlights,
            linkTakeaways,
            recommendations,
            modelId,
            null);

    public static ExecutiveSummaryGenerationOutcome Unavailable(string reason) =>
        new(
            ExecutiveSummaryStatus.Unavailable,
            null,
            string.Empty,
            string.Empty,
            [],
            [],
            [],
            null,
            reason);

    public static ExecutiveSummaryGenerationOutcome Failed(string reason) =>
        new(
            ExecutiveSummaryStatus.Failed,
            null,
            string.Empty,
            string.Empty,
            [],
            [],
            [],
            null,
            reason);
}
