namespace InboxHero.EmailSendingService.Actors.Messages;

public sealed record ProcessJourneyEmailBatch(
    Guid BatchId,
    Guid JourneyId,
    Guid CampaignId,
    Guid TenantId,
    string CacheMetadataKey,
    string CacheContactsKey,
    string CacheContactsPendingKey,
    string CacheHtmlTemplateKey,
    string CacheLinksKey,
    int RecipientCount);
