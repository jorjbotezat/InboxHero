namespace InboxHero.Shared.Contracts.Journeys;

public sealed record JourneyEmailBatchQueuedEvent(
    Guid BatchId,
    Guid JourneyId,
    Guid CampaignId,
    Guid TenantId,
    string CacheMetadataKey,
    string CacheContactsKey,
    string CacheContactsPendingKey,
    string CacheHtmlTemplateKey,
    string CacheLinksKey,
    int RecipientCount) : DomainEvent, IRequest;
