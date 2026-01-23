using System.Text.Json;

using Grpc.Core;

using InboxHero.CampaignService.Events;
using InboxHero.SegmentationService.Grpc.Protos.Segments;

using StackExchange.Redis;

namespace InboxHero.CampaignService.EventHandlers;

public sealed class CampaignStartingDomainEventHandler(
    ILogger<CampaignStartingDomainEventHandler> logger,
    ICampaignRepository campaignRepository,
    ListSegmentContactsService.ListSegmentContactsServiceClient listCampaignServiceClient,
    IConnectionMultiplexer redisConnection
    ) : IRequestHandler<CampaignStartingDomainEvent>
{
    private readonly ILogger<CampaignStartingDomainEventHandler> _logger = logger;
    private readonly ICampaignRepository _campaignRepository = campaignRepository;
    private readonly ListSegmentContactsService.ListSegmentContactsServiceClient _listCampaignServiceClient = listCampaignServiceClient;
    private readonly IDatabase _redisDb = redisConnection.GetDatabase();

    private const string CacheKeyPrefix = "campaign:contacts";

    public async Task Handle(CampaignStartingDomainEvent request, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Handling CampaignStartingDomainEvent for CampaignId: {CampaignId}, TenantId: {TenantId}",
            request.CampaignId, request.TenantId);

        var campaign = await _campaignRepository.GetByIdAsync(request.CampaignId, request.TenantId, cancellationToken);
        if (campaign is null)
        {
            _logger.LogWarning("Campaign with ID: {CampaignId} not found for TenantId: {TenantId}", request.CampaignId, request.TenantId);
            return;

        }

        //  campaign.Starting();
        //  await _campaignRepository.UpdateAsync(campaign, cancellationToken);

        var cacheKey = GetCacheKey(campaign.TenantId, campaign.Id);
        var ttl = CalculateCacheTtl(campaign.ScheduledAt);
        var contactCount = 0;

        using var streamingCall = _listCampaignServiceClient.StreamSegmentContacts(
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

        _logger.LogInformation("Resolved and cached {Count} contacts for CampaignId: {CampaignId}, SegmentId: {SegmentId} with TTL: {Ttl}",
            contactCount, request.CampaignId, campaign.SegmentId, ttl);
    }

    private static string GetCacheKey(Guid tenantId, Guid campaignId)
        => $"{CacheKeyPrefix}:{tenantId}:{campaignId}";

    private static TimeSpan CalculateCacheTtl(DateTime? scheduledAt)
    {
        // Default TTL of 24 hours if no scheduled time, otherwise calculate from scheduled time
        // Adding buffer time for campaign processing
        const int DefaultTtlHours = 24;
        const int BufferHours = 2;

        if (scheduledAt is null || scheduledAt <= DateTime.UtcNow)
        {
            return TimeSpan.FromHours(DefaultTtlHours);
        }

        var timeUntilScheduled = scheduledAt.Value - DateTime.UtcNow;
        return timeUntilScheduled.Add(TimeSpan.FromHours(BufferHours));
    }

    private sealed class CachedContact
    {
        public string Id { get; set; } = default!;
        public string TenantId { get; set; } = default!;
        public string Email { get; set; } = default!;
        public string FirstName { get; set; } = default!;
        public string LastName { get; set; } = default!;
        public ContactProcessingStatus Status { get; set; }
    }

    private enum ContactProcessingStatus
    {
        NotProcessed,
        Processing,
        Processed,
        Failed
    }
}
