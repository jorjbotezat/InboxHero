namespace InboxHero.JourneyService.Infrastructure.Clients;

public sealed record JourneyStepCacheKeys(
    string CacheHtmlTemplateKey,
    string CacheMetadataKey,
    string CacheLinksKey);
