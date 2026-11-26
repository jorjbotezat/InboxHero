namespace InboxHero.AnalyticsService.Infrastructure.AI;

public interface ICampaignExecutiveSummaryGenerator
{
    Task<ExecutiveSummaryGenerationOutcome> GenerateAsync(
        CampaignMetricsInput input,
        CancellationToken cancellationToken);
}
