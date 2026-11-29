using InboxHero.AnalyticsService.Features.Exports.StartCampaignExcel;
using InboxHero.AnalyticsService.Features.Snapshots.GetCampaignSnapshot;
using InboxHero.AnalyticsService.Features.Summaries;
using InboxHero.AnalyticsService.Features.Summaries.GenerateExecutiveSummary;
using InboxHero.AnalyticsService.Features.Summaries.GetCampaignSummary;
using InboxHero.AnalyticsService.Features.Summaries.GetExecutiveSummary;
using InboxHero.AnalyticsService.Features.Summaries.GetLinkSummaries;
using InboxHero.AnalyticsService.Infrastructure.AI;

namespace InboxHero.AnalyticsService.Serialization;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(CampaignSummaryResponse))]
[JsonSerializable(typeof(LinkSummaryResponse))]
[JsonSerializable(typeof(List<LinkSummaryResponse>))]
[JsonSerializable(typeof(IReadOnlyList<LinkSummaryResponse>))]
[JsonSerializable(typeof(CampaignLiveMetricsResponse))]
[JsonSerializable(typeof(CampaignSnapshotResponse))]
[JsonSerializable(typeof(GenerateExecutiveSummaryRequest))]
[JsonSerializable(typeof(CampaignExecutiveSummaryResponse))]
[JsonSerializable(typeof(ExecutiveSummaryMetricsItem))]
[JsonSerializable(typeof(EngagementHighlightItem))]
[JsonSerializable(typeof(IReadOnlyList<EngagementHighlightItem>))]
[JsonSerializable(typeof(List<EngagementHighlightItem>))]
[JsonSerializable(typeof(LinkHeatmapDistributionItem))]
[JsonSerializable(typeof(IReadOnlyList<LinkHeatmapDistributionItem>))]
[JsonSerializable(typeof(ActionableRecommendationItem))]
[JsonSerializable(typeof(IReadOnlyList<ActionableRecommendationItem>))]
[JsonSerializable(typeof(List<ActionableRecommendationItem>))]
[JsonSerializable(typeof(IReadOnlyList<string>))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(ExecutiveSummaryStatus))]
[JsonSerializable(typeof(ExecutiveVerdict))]
[JsonSerializable(typeof(InsightSentiment))]
[JsonSerializable(typeof(RecommendationPriority))]
[JsonSerializable(typeof(CampaignMetricsPromptPayload))]
[JsonSerializable(typeof(AiExecutiveSummaryOutput))]
[JsonSerializable(typeof(AiEngagementHighlightOutput))]
[JsonSerializable(typeof(AiRecommendationOutput))]
[JsonSerializable(typeof(ExportJobSnapshot))]
[JsonSerializable(typeof(ExportJobStatus))]
[JsonSerializable(typeof(StartCampaignExcelExportResponse))]
internal sealed partial class AnalyticsJsonContext : JsonSerializerContext;
