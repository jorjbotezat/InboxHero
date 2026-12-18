namespace InboxHero.AnalyticsService.EventHandlers;

public sealed class CampaignStartedDomainEventHandler(
    AnalyticsDbContext db,
    IConnectionMultiplexer redis,
    ITrackingMetadataCache trackingCache,
    ICampaignRecipientPersistenceQueue recipientPersistenceQueue,
    ILogger<CampaignStartedDomainEventHandler> logger,
    IEmbeddingGenerator<string, Embedding<float>>? embeddingGenerator = null)
    : IRequestHandler<CampaignStartedDomainEvent>
{
    private readonly IDatabase _redisDb = redis.GetDatabase();
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task Handle(CampaignStartedDomainEvent request, CancellationToken cancellationToken)
    {
        // Pre-warm HybridCache with Campaign -> TenantId immediately
        await trackingCache.SetCampaignTenantIdAsync(request.Id, request.TenantId, cancellationToken);

        var existingSnapshot = await db.CampaignSnapshots
            .AsNoTracking()
            .FirstOrDefaultAsync(
                s => s.CampaignId == request.Id && s.TenantId == request.TenantId,
                cancellationToken);

        if (existingSnapshot is { RecipientsPersisted: true })
        {
            logger.LogWarning(
                "CampaignStartedDomainEvent already processed. Skipping. CampaignId={CampaignId}",
                request.Id);
            return;
        }

        if (existingSnapshot is null)
        {
            await PersistSnapshotAndLinksAsync(request, cancellationToken);
        }

        // Decouple bulk recipient persistence from the Kafka consumer loop so large
        // campaigns never stall offset commits or trigger rebalance storms.
        await recipientPersistenceQueue.EnqueueAsync(request, cancellationToken);
    }

    private async Task PersistSnapshotAndLinksAsync(
        CampaignStartedDomainEvent request,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var campaignLinks = await PersistLinksAsync(request);

        foreach (var link in campaignLinks)
        {
            await trackingCache.SetLinkInfoAsync(
                new CachedLinkInfo(link.Id, link.CampaignId, link.TenantId, link.OriginalUrl),
                cancellationToken);
        }

        var snapshot = await BuildSnapshotAsync(request, now, campaignLinks, cancellationToken);
        db.CampaignSnapshots.Add(snapshot);

        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Persisted campaign snapshot and links for CampaignId: {CampaignId}",
            request.Id);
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
        DateTimeOffset now,
        List<CampaignLink> campaignLinks,
        CancellationToken cancellationToken)
    {
        var metadata = await GetJsonOrWarnAsync<CachedCampaignMetadata>(
            request.CacheMetadataKey, "Campaign metadata", request.Id);
        var segment = await GetJsonOrWarnAsync<CachedSegment>(
            request.CacheSegmentedKey, "Segment snapshot", request.Id);
        var (templateId, htmlTemplate) = await GetCachedTemplateAsync(request.CacheHtmlTemplateKey);

        var snapshotName = metadata?.Name ?? string.Empty;
        var snapshotSubject = metadata?.Subject ?? string.Empty;
        var embeddingText = CampaignTargetEmbeddingTextBuilder.Build(
            snapshotName,
            snapshotSubject,
            campaignLinks.Select(l => l.OriginalUrl));
        var embedding = await CampaignTargetEmbeddingTextBuilder.GenerateSafeVectorAsync(
            embeddingGenerator,
            embeddingText,
            logger,
            cancellationToken);

        return new CampaignSnapshot
        {
            Id = Guid.CreateVersion7(),
            CampaignId = request.Id,
            TenantId = request.TenantId,
            CampaignName = snapshotName,
            FromName = metadata?.FromName ?? string.Empty,
            FromEmail = metadata?.FromEmail ?? string.Empty,
            Subject = snapshotSubject,
            SegmentId = segment is not null && Guid.TryParse(segment.SegmentId, out var segId) ? segId : Guid.Empty,
            SegmentName = segment?.Name ?? string.Empty,
            SegmentCriteriaJson = segment?.CriteriaJson ?? "{}",
            TemplateId = templateId,
            HtmlTemplate = htmlTemplate,
            RecipientCount = 0,
            RecipientsPersisted = false,
            CreatedAt = now,
            Embedding = embedding
        };
    }

    private async Task<T?> GetJsonOrWarnAsync<T>(string key, string resourceName, Guid campaignId)
    {
        var value = await GetJsonAsync<T>(key);
        if (value is null)
        {
            logger.LogWarning(
                "{ResourceName} missing in Redis (key={Key}). Snapshot created with empty fields. CampaignId={CampaignId}",
                resourceName, key, campaignId);
        }

        return value;
    }

    private async Task<(Guid TemplateId, string HtmlTemplate)> GetCachedTemplateAsync(string cacheHtmlTemplateKey)
    {
        var cachedTemplateValue = await _redisDb.StringGetAsync(cacheHtmlTemplateKey);
        if (!cachedTemplateValue.HasValue)
        {
            return (Guid.Empty, string.Empty);
        }

        var rawTemplate = cachedTemplateValue.ToString();
        try
        {
            var cachedTemplate = JsonSerializer.Deserialize<CachedCampaignTemplate>(rawTemplate, JsonOptions);
            return cachedTemplate is not null
                ? (cachedTemplate.TemplateId, cachedTemplate.HtmlTemplate)
                : (Guid.Empty, rawTemplate);
        }
        catch (JsonException)
        {
            return (Guid.Empty, rawTemplate);
        }
    }

    private sealed record LinkSnapshot(Guid LinkId, string OriginalUrl, int Position);
}
