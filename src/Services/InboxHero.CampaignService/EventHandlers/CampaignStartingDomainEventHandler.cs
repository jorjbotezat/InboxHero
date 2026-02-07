using System.Text.Json;

using Grpc.Core;

using InboxHero.CampaignService.Events;
using InboxHero.SegmentationService.Grpc.Protos.Segments;
using InboxHero.Shared.Contracts.Campaigns;
using InboxHero.Shared.Contracts.Contacts;

using InboxHeroInboxHero.CampaignService.Grpc.Protos.EmailTemplate;

using StackExchange.Redis;

namespace InboxHero.CampaignService.EventHandlers;

public sealed class CampaignStartingDomainEventHandler(
    ILogger<CampaignStartingDomainEventHandler> logger,
    CampaignDbContext dbContext,
    ListSegmentContactsService.ListSegmentContactsServiceClient listCampaignServiceClient,
    GetHtmlEmailTemplateService.GetHtmlEmailTemplateServiceClient getHtmlEmailTemplateClient,
    IConnectionMultiplexer redisConnection
    ) : IRequestHandler<CampaignStartingDomainEvent>
{
    private readonly IDatabase _redisDb = redisConnection.GetDatabase();

    private const string CacheContactsKeyPrefix = "campaign:contacts";
    private const string CacheHtmlTemplateKeyPrefix = "campaign:htmltemplate";
    private const string CacheMetadataKeyPrefix = "campaign:metadata";

    public async Task Handle(CampaignStartingDomainEvent request, CancellationToken cancellationToken)
    {
        logger.LogInformation("Handling CampaignStartingDomainEvent for CampaignId: {CampaignId}, TenantId: {TenantId}",
            request.CampaignId, request.TenantId);

        Campaign? campaign = await dbContext.Campaigns
            .FirstOrDefaultAsync(c => c.Id == request.CampaignId && c.TenantId == request.TenantId, cancellationToken);

        if (campaign is null)
        {
            logger.LogWarning("Campaign with ID: {CampaignId} not found for TenantId: {TenantId}", request.CampaignId, request.TenantId);
            return;

        }
        try
        {
            campaign.Starting();
            await dbContext.SaveChangesAsync(cancellationToken);

            var cacheKey = GetCacheKey(campaign.TenantId, campaign.Id);
            var ttl = TimeSpan.FromDays(30);
            await CacheContacts(request, campaign, cacheKey, ttl, cancellationToken);

            await CacheHtmlTemplate(campaign, ttl, cancellationToken);

            await CacheCampaignMetadata(campaign, ttl);

            campaign.Start();
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error in campaign {campaignId} processing", campaign.Id);
            campaign.Failed();
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task CacheHtmlTemplate(Campaign campaign, TimeSpan ttl, CancellationToken cancellationToken)
    {
        var htmlTemplateCacheKey = $"{CacheHtmlTemplateKeyPrefix}:{campaign.TenantId}:{campaign.Id}";
        var htmlTemplate = await getHtmlEmailTemplateClient.GetHtmlEmailTemplateAsync(
            new GetHtmlEmailTemplateRequest
            {
                TemplateId = campaign.TemplateId.ToString(),
                TenantId = campaign.TenantId.ToString()
            },
            deadline: DateTime.UtcNow.AddMinutes(2),
            cancellationToken: cancellationToken);
        await _redisDb.StringSetAsync(htmlTemplateCacheKey, JsonSerializer.Serialize(htmlTemplate), ttl);
    }

    private async Task CacheContacts(CampaignStartingDomainEvent request, Campaign campaign, string cacheKey, TimeSpan ttl, CancellationToken cancellationToken)
    {
        var contactCount = 0;

        using var streamingCall = listCampaignServiceClient.StreamSegmentContacts(
            new StreamSegmentContactsRequest
            {
                SegmentId = campaign.SegmentId.ToString(),
                TenantId = campaign.TenantId.ToString()
            },
            deadline: DateTime.UtcNow.AddMinutes(5),
            cancellationToken: cancellationToken);

        await foreach (var contact in streamingCall.ResponseStream.ReadAllAsync(cancellationToken))
        {
            var cachedContact = new CachedContact
            {
                Id = contact.Id,
                TenantId = contact.TenantId,
                Email = contact.Email,
                FirstName = contact.FirstName,
                LastName = contact.LastName,
                Status = ContactProcessingStatus.NotProcessed
            };

            await _redisDb.HashSetAsync(cacheKey, contact.Id, JsonSerializer.Serialize(cachedContact));
            contactCount++;
        }

        if (contactCount > 0)
        {
            await _redisDb.KeyExpireAsync(cacheKey, ttl);
        }

        logger.LogInformation("Resolved and cached {Count} contacts for CampaignId: {CampaignId}, SegmentId: {SegmentId} with TTL: {Ttl}",
            contactCount, request.CampaignId, campaign.SegmentId, ttl);
    }

    private static string GetCacheKey(Guid tenantId, Guid campaignId)
        => $"{CacheContactsKeyPrefix}:{tenantId}:{campaignId}";

    private async Task CacheCampaignMetadata(Campaign campaign, TimeSpan ttl)
    {
        var metadataKey = $"{CacheMetadataKeyPrefix}:{campaign.TenantId}:{campaign.Id}";
        var metadata = new CachedCampaignMetadata
        {
            FromName = campaign.FromName,
            FromEmail = campaign.FromEmail,
            Subject = campaign.Subject
        };
        await _redisDb.StringSetAsync(metadataKey, JsonSerializer.Serialize(metadata), ttl);

        logger.LogInformation("Cached campaign metadata for CampaignId: {CampaignId}", campaign.Id);
    }

}
