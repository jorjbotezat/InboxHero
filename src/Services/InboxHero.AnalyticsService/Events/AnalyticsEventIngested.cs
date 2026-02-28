namespace InboxHero.AnalyticsService.Events;

public sealed record AnalyticsEventIngested(
    string Id,
    AnalyticsEventType EventType,
    Guid CampaignId,
    Guid ContactId,
    Guid TenantId,
    DateTimeOffset Timestamp,
    Guid? LinkId,
    string? Url,
    string? UserAgent,
    string? IpHash) : IRequest;
