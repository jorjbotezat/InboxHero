using InboxHero.AnalyticsService.Infrastructure;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.Shared.Contracts.Segments;

namespace InboxHero.AnalyticsService.EventHandlers;

public sealed class CampaignStartedDomainEventHandler(
    AnalyticsDbContext db,
    IConnectionMultiplexer redis,
    ITrackingMetadataCache trackingCache,
    ILogger<CampaignStartedDomainEventHandler> logger)
    : IRequestHandler<CampaignStartedDomainEvent>
{
    private readonly IDatabase _redisDb = redis.GetDatabase();
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task Handle(CampaignStartedDomainEvent request, CancellationToken cancellationToken)
    {
        // Idempotency: skip if snapshot already exists (Kafka redeliver guard)
        var alreadyProcessed = await db.CampaignSnapshots
            .AnyAsync(s => s.CampaignId == request.Id && s.TenantId == request.TenantId, cancellationToken);

        if (alreadyProcessed)
        {
            logger.LogWarning(
                "CampaignStartedDomainEvent already processed. Skipping. CampaignId={CampaignId}",
                request.Id);
            return;
        }

        var now = DateTimeOffset.UtcNow;

        // Persist links and snapshot first — independent of the bulk recipient import.
        // Previously SaveChangesAsync was called only after PersistRecipientsAsync; if the
        // binary COPY threw, neither links nor snapshot were ever committed.
        var campaignLinks = await PersistLinksAsync(request);

        var snapshot = await BuildSnapshotAsync(request, now);
        db.CampaignSnapshots.Add(snapshot);

        await db.SaveChangesAsync(cancellationToken);

        // Pre-warm HybridCache so tracking hits immediately hit L1 RAM / L2 Redis
        await trackingCache.SetCampaignTenantIdAsync(request.Id, request.TenantId, cancellationToken);
        foreach (var link in campaignLinks)
        {
            await trackingCache.SetLinkInfoAsync(
                new CachedLinkInfo(link.Id, link.CampaignId, link.TenantId, link.OriginalUrl),
                cancellationToken);
        }

        logger.LogInformation(
            "Persisted campaign snapshot and links for CampaignId: {CampaignId}",
            request.Id);

        // Bulk-import recipients separately — uses raw Npgsql binary COPY, outside EF.
        var recipientCount = await PersistRecipientsAsync(request, now, cancellationToken);

        // Update recipient count on the already-saved snapshot
        await db.CampaignSnapshots
            .Where(s => s.CampaignId == request.Id && s.TenantId == request.TenantId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RecipientCount, recipientCount), cancellationToken);

        logger.LogInformation(
            "Persisted {RecipientCount} recipients for CampaignId: {CampaignId}",
            recipientCount, request.Id);
    }

    private async Task<T?> GetJsonAsync<T>(string key)
    {
        var value = await _redisDb.StringGetAsync(key);
        return value.HasValue ? JsonSerializer.Deserialize<T>(value.ToString(), JsonOptions) : default;
    }

    private async Task<List<CampaignLink>> PersistLinksAsync(
        CampaignStartedDomainEvent request)
    {
        var linksJson = await _redisDb.StringGetAsync(request.CacheLinksKey);

        if (!linksJson.HasValue)
        {
            logger.LogWarning(
                "No links data in Redis for CampaignId={CampaignId} (key={Key})",
                request.Id, request.CacheLinksKey);
            return [];
        }

        var linkSnapshots = JsonSerializer.Deserialize<List<LinkSnapshot>>(linksJson.ToString(), JsonOptions) ?? [];

        if (linkSnapshots.Count == 0)
        {
            logger.LogInformation(
                "Template has no extracted links for CampaignId={CampaignId}",
                request.Id);
            return [];
        }

        var campaignLinks = linkSnapshots
            .ConvertAll(link => new CampaignLink(link.LinkId, request.TenantId, request.Id, link.OriginalUrl, link.Position));

        db.CampaignLinks.AddRange(campaignLinks);

        logger.LogInformation(
            "Queued {Count} campaign links for CampaignId={CampaignId}",
            campaignLinks.Count, request.Id);

        return campaignLinks;
    }

    private async Task<CampaignSnapshot> BuildSnapshotAsync(
        CampaignStartedDomainEvent request,
        DateTimeOffset now)
    {
        var metadata = await GetJsonAsync<CachedCampaignMetadata>(request.CacheMetadataKey);
        if (metadata is null)
        {
            logger.LogWarning(
                "Campaign metadata missing in Redis (key={Key}). Snapshot created with empty fields. CampaignId={CampaignId}",
                request.CacheMetadataKey, request.Id);
        }

        var segment = await GetJsonAsync<CachedSegment>(request.CacheSegmentedKey);
        if (segment is null)
        {
            logger.LogWarning(
                "Segment snapshot missing in Redis (key={Key}). Snapshot created with empty fields. CampaignId={CampaignId}",
                request.CacheSegmentedKey, request.Id);
        }

        var templateId = Guid.Empty;
        var htmlTemplate = string.Empty;

        var cachedTemplateValue = await _redisDb.StringGetAsync(request.CacheHtmlTemplateKey);
        if (cachedTemplateValue.HasValue)
        {
            try
            {
                var cachedTemplate = JsonSerializer.Deserialize<CachedCampaignTemplate>(
                    cachedTemplateValue.ToString(),
                    JsonOptions);

                if (cachedTemplate is not null)
                {
                    templateId = cachedTemplate.TemplateId;
                    htmlTemplate = cachedTemplate.HtmlTemplate;
                }
                else
                {
                    htmlTemplate = cachedTemplateValue.ToString();
                }
            }
            catch (JsonException)
            {
                htmlTemplate = cachedTemplateValue.ToString();
            }
        }

        return new CampaignSnapshot
        {
            Id = Guid.CreateVersion7(),
            CampaignId = request.Id,
            TenantId = request.TenantId,
            CampaignName = metadata?.Name ?? string.Empty,
            FromName = metadata?.FromName ?? string.Empty,
            FromEmail = metadata?.FromEmail ?? string.Empty,
            Subject = metadata?.Subject ?? string.Empty,
            SegmentId = segment is not null && Guid.TryParse(segment.SegmentId, out var segId) ? segId : Guid.Empty,
            SegmentName = segment?.Name ?? string.Empty,
            SegmentCriteriaJson = segment?.CriteriaJson ?? "{}",
            TemplateId = templateId,
            HtmlTemplate = htmlTemplate,
            RecipientCount = 0,
            CreatedAt = now
        };
    }

    private async Task<int> PersistRecipientsAsync(
        CampaignStartedDomainEvent request,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var count = 0;
        await db.Database.OpenConnectionAsync(cancellationToken);

        try
        {
            var connection = (NpgsqlConnection)db.Database.GetDbConnection();
            const string copyCommand = "COPY \"CampaignRecipients\" (\"Id\", \"CampaignId\", \"TenantId\", \"ContactId\", \"ContactContent\", \"CreatedAt\") FROM STDIN (FORMAT BINARY)";

            await using var importer = await connection.BeginBinaryImportAsync(copyCommand, cancellationToken);

            foreach (var entry in _redisDb.HashScan(request.CacheContactsKey, pageSize: 500))
            {
                var rawContact = entry.Value.ToString();
                if (string.IsNullOrWhiteSpace(rawContact))
                {
                    continue;
                }

                var contact = JsonSerializer.Deserialize<ContactSearchDocument>(rawContact, JsonOptions);
                if (contact is null)
                {
                    continue;
                }

                var contactId = contact.Id;

                if (contactId == Guid.Empty)
                {
                    continue;
                }

                await importer.StartRowAsync(cancellationToken);
                await importer.WriteAsync(Guid.CreateVersion7(), cancellationToken);
                await importer.WriteAsync(request.Id, cancellationToken);
                await importer.WriteAsync(request.TenantId, cancellationToken);
                await importer.WriteAsync(contactId, cancellationToken);
                await importer.WriteAsync(JsonSerializer.Serialize(contact, JsonOptions), NpgsqlDbType.Jsonb, cancellationToken);
                await importer.WriteAsync(now, NpgsqlDbType.TimestampTz, cancellationToken);

                count++;
            }

            await importer.CompleteAsync(cancellationToken);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }

        return count;
    }

    private sealed record LinkSnapshot(Guid LinkId, string OriginalUrl, int Position);
}
