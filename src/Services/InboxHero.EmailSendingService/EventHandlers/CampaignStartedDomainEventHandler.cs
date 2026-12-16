namespace InboxHero.EmailSendingService.EventHandlers;

public sealed class CampaignStartedDomainEventHandler(IRequiredActor<TenantCoordinatorActor> actor)
    : IRequestHandler<CampaignStartedDomainEvent>
{
    // Prefixes as defined by CampaignService.CampaignStartingDomainEventHandler
    private const string ContactsPrefix = "campaign:contacts";
    private const string PendingPrefix = "campaign:contacts:pending";
    private const string HtmlTemplatePrefix = "campaign:htmltemplate";
    private const string MetadataPrefix = "campaign:metadata";
    private const string LinksPrefix = "campaign:links";
    private const string SegmentationPrefix = "campaign:segmentation";

    public Task Handle(CampaignStartedDomainEvent notification, CancellationToken cancellationToken)
    {
        // Defence-in-depth: verify every cache key embeds the declared tenant and campaign
        // (or tenant + segment for the shared segment snapshot key).
        // A crafted event with a mismatched key would otherwise read another tenant's data.
        ValidateCacheKey(notification.CacheContactsKey, ContactsPrefix, notification.TenantId, notification.Id);
        ValidateCacheKey(notification.CacheContactsPendingKey, PendingPrefix, notification.TenantId, notification.Id);
        ValidateCacheKey(notification.CacheHtmlTemplateKey, HtmlTemplatePrefix, notification.TenantId, notification.Id);
        ValidateCacheKey(notification.CacheMetadataKey, MetadataPrefix, notification.TenantId, notification.Id);
        ValidateCacheKey(notification.CacheLinksKey, LinksPrefix, notification.TenantId, notification.Id);
        ValidateSegmentedCacheKey(notification.CacheSegmentedKey, notification.TenantId);

        actor.ActorRef.Tell(new StartCampaignProcessing(
            notification.Id,
            notification.TenantId,
            notification.CacheContactsKey,
            notification.CacheContactsPendingKey,
            notification.CacheHtmlTemplateKey,
            notification.CacheMetadataKey,
            notification.CacheLinksKey,
            notification.CacheSegmentedKey));

        return Task.CompletedTask;
    }

    private static void ValidateCacheKey(string key, string expectedPrefix, Guid tenantId, Guid campaignId)
    {
        var expected = $"{expectedPrefix}:{tenantId}:{campaignId}";
        if (!key.Equals(expected, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Cache key '{key}' does not match expected pattern '{expected}'. Possible cross-tenant key injection.");
        }
    }

    private static void ValidateSegmentedCacheKey(string key, Guid tenantId)
    {
        var expectedPrefix = $"{SegmentationPrefix}:{tenantId}:";
        if (!key.StartsWith(expectedPrefix, StringComparison.Ordinal) ||
            !Guid.TryParse(key[expectedPrefix.Length..], out var segmentId) ||
            segmentId == Guid.Empty)
        {
            throw new InvalidOperationException(
                $"Cache key '{key}' does not match expected pattern '{expectedPrefix}<segmentId>'. Possible cross-tenant key injection.");
        }
    }
}

