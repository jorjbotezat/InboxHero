namespace InboxHero.JourneyService.Infrastructure.Execution;

public sealed class RedisJourneyEmailBatchDispatcher(
    IConnectionMultiplexer redisConnection,
    JourneyMetrics metrics) : IJourneyEmailBatchDispatcher
{
    private static readonly TimeSpan BatchTtl = TimeSpan.FromDays(1);
    private static readonly TimeSpan CampaignAssetTtl = TimeSpan.FromDays(30);

    private readonly IDatabase _redisDb = redisConnection.GetDatabase();

    public async Task<Guid> QueueEmailBatchAsync(
        JourneyDbContext dbContext,
        Guid tenantId,
        Guid journeyId,
        Guid campaignId,
        IReadOnlyList<JourneyBatchContactItem> recipients,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var batchId = Guid.CreateVersion7();
        var contactsKey = $"journey:batch:{tenantId}:{batchId}:contacts";
        var pendingKey = $"journey:batch:{tenantId}:{batchId}:pending";
        var htmlTemplateKey = $"campaign:htmltemplate:{tenantId}:{campaignId}";
        var metadataKey = $"campaign:metadata:{tenantId}:{campaignId}";
        var linksKey = $"campaign:links:{tenantId}:{campaignId}";

        var entries = recipients
            .Select(r => new HashEntry(
                r.Contact.Id.ToString(),
                JsonSerializer.Serialize(r, SharedContractsJsonContext.Default.JourneyBatchContactItem)))
            .ToArray();
        var pendingMembers = recipients.Select(r => (RedisValue)r.Contact.Id.ToString()).ToArray();

        await _redisDb.HashSetAsync(contactsKey, entries);
        await _redisDb.SetAddAsync(pendingKey, pendingMembers);
        await _redisDb.KeyExpireAsync(contactsKey, BatchTtl);
        await _redisDb.KeyExpireAsync(pendingKey, BatchTtl);

        // Refresh TTL on shared JourneyStep campaign assets so evergreen journeys never expire.
        await _redisDb.KeyExpireAsync(htmlTemplateKey, CampaignAssetTtl);
        await _redisDb.KeyExpireAsync(metadataKey, CampaignAssetTtl);
        await _redisDb.KeyExpireAsync(linksKey, CampaignAssetTtl);

        var evt = new JourneyEmailBatchQueuedEvent(
            batchId,
            journeyId,
            campaignId,
            tenantId,
            metadataKey,
            contactsKey,
            pendingKey,
            htmlTemplateKey,
            linksKey,
            recipients.Count);

        dbContext.OutboxMessages.Add(new OutboxMessage
        {
            Id = Guid.CreateVersion7().ToString(),
            Type = nameof(JourneyEmailBatchQueuedEvent),
            Payload = JsonSerializer.Serialize(evt, SharedContractsJsonContext.Default.JourneyEmailBatchQueuedEvent),
            OccurredOn = DateTime.UtcNow,
            Processed = false,
            TenantId = tenantId
        });

        metrics.RecordEmailsQueued(recipients.Count);
        return batchId;
    }
}
