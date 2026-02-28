namespace InboxHero.AnalyticsService.Events;

public sealed record CampaignStartedDomainEvent(
    Guid Id,
    Guid TenantId,
    string CacheMetadataKey,
    string CacheContactsKey,
    string CacheSegmentedKey,
    string CacheHtmlTemplateKey,
    string CacheLinksKey) : DomainEvent, IRequest;
