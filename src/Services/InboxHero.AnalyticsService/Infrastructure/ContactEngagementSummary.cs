namespace InboxHero.AnalyticsService.Infrastructure;

public sealed record ContactEngagementSummary(
    string DeliveryStatus,
    DateTimeOffset? SentAt,
    List<AnalyticsEvent> OpenEvents,
    List<AnalyticsEvent> ClickEvents,
    DateTimeOffset? FirstOpenedAt,
    DateTimeOffset? LastOpenedAt,
    DateTimeOffset? LastClickedAt,
    IReadOnlyList<string> ClickedUrls);
