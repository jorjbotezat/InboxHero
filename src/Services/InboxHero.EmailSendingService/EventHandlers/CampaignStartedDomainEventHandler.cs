namespace InboxHero.EmailSendingService.EventHandlers;

public sealed class CampaignStartedDomainEventHandler(IRequiredActor<TenantCoordinatorActor> actor)
    : IRequestHandler<CampaignStartedDomainEvent>
{
    // Prefixes as defined by CampaignService.CampaignStartingDomainEventHandler
    private const string ContactsPrefix     = "campaign:contacts";
    private const string PendingPrefix      = "campaign:contacts:pending";
    private const string HtmlTemplatePrefix = "campaign:htmltemplate";
    private const string MetadataPrefix     = "campaign:metadata";
    private const string LinksPrefix        = "campaign:links";

    public Task Handle(CampaignStartedDomainEvent notification, CancellationToken cancellationToken)
    {
        // Defence-in-depth: verify every cache key embeds the declared tenant and campaign.
        // A crafted event with a mismatched key would otherwise read another tenant's data.
        ValidateCacheKey(notification.CacheContactsKey,     ContactsPrefix,     notification.TenantId, notification.Id);
        ValidateCacheKey(notification.CacheContactsPendingKey, PendingPrefix,   notification.TenantId, notification.Id);
        ValidateCacheKey(notification.CacheHtmlTemplateKey, HtmlTemplatePrefix, notification.TenantId, notification.Id);
        ValidateCacheKey(notification.CacheMetadataKey,     MetadataPrefix,     notification.TenantId, notification.Id);
        ValidateCacheKey(notification.CacheLinksKey,        LinksPrefix,        notification.TenantId, notification.Id);

        actor.ActorRef.Tell(new StartCampaignProcessing(
            notification.Id,
            notification.TenantId,
            notification.CacheContactsKey,
            notification.CacheContactsPendingKey,
            notification.CacheHtmlTemplateKey,
            notification.CacheMetadataKey,
            notification.CacheLinksKey));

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
}

