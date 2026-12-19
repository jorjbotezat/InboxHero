namespace InboxHero.Shared.ElasticSearch;

public sealed record EngagementRebuildEvent(
    Guid TenantId,
    Guid ContactId,
    Guid CampaignId,
    string EventType,
    Guid? LinkId,
    string? Url,
    DateTimeOffset Timestamp);
