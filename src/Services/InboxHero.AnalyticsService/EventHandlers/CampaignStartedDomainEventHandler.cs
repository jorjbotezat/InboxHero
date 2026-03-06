using System.Text.Json;
using System.Text.Json.Serialization;
using System.Linq;

using InboxHero.AnalyticsService.Domain;
using InboxHero.AnalyticsService.Events;
using InboxHero.AnalyticsService.Infrastructure.DbContexts;
using InboxHero.Shared.Contracts.Campaigns;
using InboxHero.Shared.Contracts.Segments;

using StackExchange.Redis;

namespace InboxHero.AnalyticsService.EventHandlers;

public sealed class CampaignStartedDomainEventHandler(
    AnalyticsDbContext db,
    IConnectionMultiplexer redis,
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

        await PersistLinksAsync(request);

        var snapshot = await BuildSnapshotAsync(request, now);
        db.CampaignSnapshots.Add(snapshot);

        var recipientCount = await PersistRecipientsAsync(request, now, cancellationToken);
        snapshot.RecipientCount = recipientCount;

        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Persisted campaign snapshot for CampaignId: {CampaignId} with {RecipientCount} recipients",
            request.Id,
            recipientCount);
    }

    private async Task<T?> GetJsonAsync<T>(string key)
    {
        var value = await _redisDb.StringGetAsync(key);
        return value.HasValue ? JsonSerializer.Deserialize<T>(value.ToString(), JsonOptions) : default;
    }

    private async Task PersistLinksAsync(
        CampaignStartedDomainEvent request)
    {
        var linksJson = await _redisDb.StringGetAsync(request.CacheLinksKey);

        var linkSnapshots = linksJson.HasValue
            ? JsonSerializer.Deserialize<List<LinkSnapshot>>(linksJson.ToString(), JsonOptions) ?? []
            : [];

        if (linkSnapshots.Count == 0)
            return;

        var campaignLinks = linkSnapshots
            .ConvertAll(link => new CampaignLink(link.LinkId, request.TenantId, request.Id, link.OriginalUrl, link.Position));

        db.CampaignLinks.AddRange(campaignLinks);
    }

    private async Task<CampaignSnapshot> BuildSnapshotAsync(
        CampaignStartedDomainEvent request,
        DateTimeOffset now)
    {
        var metadata = await GetJsonAsync<CachedCampaignMetadata>(request.CacheMetadataKey);
        if (metadata is null)
            logger.LogWarning(
                "Campaign metadata missing in Redis (key={Key}). Snapshot created with empty fields. CampaignId={CampaignId}",
                request.CacheMetadataKey, request.Id);

        var segment = await GetJsonAsync<CachedSegment>(request.CacheSegmentedKey);
        if (segment is null)
            logger.LogWarning(
                "Segment snapshot missing in Redis (key={Key}). Snapshot created with empty fields. CampaignId={CampaignId}",
                request.CacheSegmentedKey, request.Id);

        var htmlTemplate = await _redisDb.StringGetAsync(request.CacheHtmlTemplateKey);

        return new CampaignSnapshot
        {
            Id = Guid.CreateVersion7(),
            CampaignId = request.Id,
            TenantId = request.TenantId,
            CampaignName = string.Empty,
            FromName = metadata?.FromName ?? string.Empty,
            FromEmail = metadata?.FromEmail ?? string.Empty,
            Subject = metadata?.Subject ?? string.Empty,
            SegmentId = segment is not null && Guid.TryParse(segment.SegmentId, out var segId) ? segId : Guid.Empty,
            SegmentName = segment?.Name ?? string.Empty,
            SegmentCriteriaJson = segment?.CriteriaJson ?? "{}",
            TemplateId = Guid.Empty,
            HtmlTemplate = htmlTemplate.HasValue ? htmlTemplate.ToString() : string.Empty,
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
                    continue;

                using var doc = JsonDocument.Parse(rawContact);
                var root = doc.RootElement;

                if (!root.TryGetProperty("id", out var idProp))
                    continue;

                var contactId = Guid.TryParse(idProp.GetString(), out var parsedId)
                    ? parsedId
                    : Guid.Empty;

                if (contactId == Guid.Empty)
                    continue;

                await importer.StartRowAsync(cancellationToken);
                await importer.WriteAsync(Guid.CreateVersion7(), cancellationToken);
                await importer.WriteAsync(request.Id, cancellationToken);
                await importer.WriteAsync(request.TenantId, cancellationToken);
                await importer.WriteAsync(contactId, cancellationToken);
                await importer.WriteAsync(rawContact, NpgsqlDbType.Jsonb, cancellationToken);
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
