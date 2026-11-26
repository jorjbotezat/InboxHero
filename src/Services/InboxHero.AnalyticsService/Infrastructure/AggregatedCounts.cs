namespace InboxHero.AnalyticsService.Infrastructure;

public sealed record AggregatedCounts(
    long EmailsSent,
    long EmailsFailed,
    long EmailsOpened,
    long UniqueOpens,
    long TotalClicks,
    long UniqueClicks);
