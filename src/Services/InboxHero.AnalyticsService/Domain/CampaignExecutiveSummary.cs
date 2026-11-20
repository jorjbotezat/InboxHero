namespace InboxHero.AnalyticsService.Domain;

public enum ExecutiveSummaryStatus
{
    NotGenerated,
    Generating,
    Completed,
    Unavailable,
    Failed
}

public enum ExecutiveVerdict
{
    Strong,
    Healthy,
    NeedsAttention,
    Underperforming
}

public enum InsightSentiment
{
    Positive,
    Neutral,
    Warning
}

public enum RecommendationPriority
{
    High,
    Medium,
    Low
}

public sealed class CampaignExecutiveSummary
{
    public Guid Id { get; set; }
    public Guid CampaignId { get; set; }
    public Guid TenantId { get; set; }
    public ExecutiveSummaryStatus Status { get; set; }
    public ExecutiveVerdict? Verdict { get; set; }
    public string Headline { get; set; } = string.Empty;
    public string Overview { get; set; } = string.Empty;
    public string HighlightsJson { get; set; } = "[]";
    public string LinkTakeawaysJson { get; set; } = "[]";
    public string RecommendationsJson { get; set; } = "[]";
    public string MetricsSnapshotJson { get; set; } = "{}";
    public string? ModelId { get; set; }
    public string? FailureReason { get; set; }
    public DateTimeOffset GeneratedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public static CampaignExecutiveSummary Create(Guid tenantId, Guid campaignId)
    {
        var now = DateTimeOffset.UtcNow;
        return new CampaignExecutiveSummary
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CampaignId = campaignId,
            Status = ExecutiveSummaryStatus.Generating,
            GeneratedAt = now,
            UpdatedAt = now
        };
    }

    public void MarkCompleted(
        ExecutiveVerdict verdict,
        string headline,
        string overview,
        string highlightsJson,
        string linkTakeawaysJson,
        string recommendationsJson,
        string metricsSnapshotJson,
        string? modelId,
        DateTimeOffset timestamp)
    {
        Status = ExecutiveSummaryStatus.Completed;
        Verdict = verdict;
        Headline = Truncate(headline, 400);
        Overview = overview;
        HighlightsJson = highlightsJson;
        LinkTakeawaysJson = linkTakeawaysJson;
        RecommendationsJson = recommendationsJson;
        MetricsSnapshotJson = metricsSnapshotJson;
        ModelId = TruncateNullable(modelId, 100);
        FailureReason = null;
        GeneratedAt = timestamp;
        UpdatedAt = timestamp;
    }

    public void MarkUnavailable(string reason, string metricsSnapshotJson, DateTimeOffset timestamp)
    {
        Status = ExecutiveSummaryStatus.Unavailable;
        Verdict = null;
        Headline = string.Empty;
        Overview = string.Empty;
        HighlightsJson = "[]";
        LinkTakeawaysJson = "[]";
        RecommendationsJson = "[]";
        MetricsSnapshotJson = metricsSnapshotJson;
        ModelId = null;
        FailureReason = TruncateNullable(reason, 500);
        GeneratedAt = timestamp;
        UpdatedAt = timestamp;
    }

    public void MarkFailed(string reason, string metricsSnapshotJson, DateTimeOffset timestamp)
    {
        Status = ExecutiveSummaryStatus.Failed;
        Verdict = null;
        Headline = string.Empty;
        Overview = string.Empty;
        HighlightsJson = "[]";
        LinkTakeawaysJson = "[]";
        RecommendationsJson = "[]";
        MetricsSnapshotJson = metricsSnapshotJson;
        ModelId = null;
        FailureReason = TruncateNullable(reason, 500);
        GeneratedAt = timestamp;
        UpdatedAt = timestamp;
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    private static string? TruncateNullable(string? value, int maxLength) =>
        value is null ? null : Truncate(value, maxLength);
}
