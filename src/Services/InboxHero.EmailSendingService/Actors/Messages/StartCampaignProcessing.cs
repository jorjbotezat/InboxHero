namespace InboxHero.EmailSendingService.Actors.Messages;

public sealed record StartCampaignProcessing(
    Guid CampaignId,
    Guid TenantId,
    string CacheContactsKey,
    string CacheContactsPendingKey,
    string CacheHtmlTemplateKey,
    string CacheMetadataKey,
    string CacheLinksKey,
    string? CacheSegmentedKey = null);
