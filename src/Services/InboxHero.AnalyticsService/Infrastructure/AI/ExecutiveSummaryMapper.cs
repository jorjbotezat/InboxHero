using InboxHero.AnalyticsService.Features.Summaries.GetExecutiveSummary;
using InboxHero.AnalyticsService.Serialization;

namespace InboxHero.AnalyticsService.Infrastructure.AI;

internal static class ExecutiveSummaryMapper
{
    private static readonly ExecutiveSummaryMetricsItem EmptyMetrics = new(
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, []);

    public static CampaignExecutiveSummaryResponse ToResponse(
        CampaignExecutiveSummary entity,
        ExecutiveSummaryMetricsItem? liveMetricsOverride = null)
    {
        var highlights = DeserializeList(entity.HighlightsJson, AnalyticsJsonContext.Default.ListEngagementHighlightItem);
        var linkTakeaways = DeserializeList(entity.LinkTakeawaysJson, AnalyticsJsonContext.Default.ListString);
        var recommendations = DeserializeList(entity.RecommendationsJson, AnalyticsJsonContext.Default.ListActionableRecommendationItem);
        var metrics = liveMetricsOverride ?? DeserializeMetrics(entity.MetricsSnapshotJson);

        return new CampaignExecutiveSummaryResponse(
            entity.CampaignId,
            entity.TenantId,
            entity.Status,
            entity.Verdict,
            entity.Headline,
            entity.Overview,
            highlights,
            linkTakeaways,
            recommendations,
            metrics,
            entity.ModelId,
            entity.FailureReason,
            entity.GeneratedAt,
            entity.UpdatedAt);
    }

    public static CampaignExecutiveSummaryResponse CreateNotGenerated(
        Guid campaignId,
        Guid tenantId,
        ExecutiveSummaryMetricsItem metrics) =>
        new(
            campaignId,
            tenantId,
            ExecutiveSummaryStatus.NotGenerated,
            null,
            string.Empty,
            string.Empty,
            [],
            [],
            [],
            metrics,
            null,
            null,
            null,
            null);

    public static string SerializeHighlights(IReadOnlyList<EngagementHighlightItem> items) =>
        JsonSerializer.Serialize(items, AnalyticsJsonContext.Default.IReadOnlyListEngagementHighlightItem);

    public static string SerializeLinkTakeaways(IReadOnlyList<string> items) =>
        JsonSerializer.Serialize(items, AnalyticsJsonContext.Default.IReadOnlyListString);

    public static string SerializeRecommendations(IReadOnlyList<ActionableRecommendationItem> items) =>
        JsonSerializer.Serialize(items, AnalyticsJsonContext.Default.IReadOnlyListActionableRecommendationItem);

    public static string SerializeMetrics(ExecutiveSummaryMetricsItem metrics) =>
        JsonSerializer.Serialize(metrics, AnalyticsJsonContext.Default.ExecutiveSummaryMetricsItem);

    private static List<T> DeserializeList<T>(string json, System.Text.Json.Serialization.Metadata.JsonTypeInfo<List<T>> typeInfo)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize(json, typeInfo) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static ExecutiveSummaryMetricsItem DeserializeMetrics(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return EmptyMetrics;
        }

        try
        {
            return JsonSerializer.Deserialize(json, AnalyticsJsonContext.Default.ExecutiveSummaryMetricsItem) ?? EmptyMetrics;
        }
        catch (JsonException)
        {
            return EmptyMetrics;
        }
    }
}
