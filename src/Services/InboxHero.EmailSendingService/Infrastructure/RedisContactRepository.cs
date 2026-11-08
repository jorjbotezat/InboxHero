namespace InboxHero.EmailSendingService.Infrastructure;

public sealed class RedisContactRepository(IConnectionMultiplexer redis) : IRedisContactRepository
{
    private readonly IDatabase _db = redis.GetDatabase();

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public async Task<IReadOnlyList<ContactSearchDocument>> ClaimNextBatchAsync(
        string contactsKey, string pendingKey, int batchSize, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        // SPOP N— atomically removes and returns up to batchSize members from the pending Set.
        // Safe for multiple replicas; no Lua script needed.
        var claimed = await _db.SetPopAsync(pendingKey, batchSize);
        if (claimed.Length == 0)
        {
            return [];
        }

        // Use native HMGET in a single Redis command/round-trip instead of 1,000 pipelined HGET commands
        var rawValues = await _db.HashGetAsync(contactsKey, claimed);

        List<ContactSearchDocument> contacts = [with(capacity: rawValues.Length)];
        foreach (var value in rawValues)
        {
            if (value.IsNullOrEmpty)
            {
                continue;
            }

            var doc = JsonSerializer.Deserialize<ContactSearchDocument>((string)value!, JsonOptions);
            if (doc is not null)
            {
                contacts.Add(doc);
            }
        }

        return contacts;
    }

    public async Task<string?> GetHtmlTemplateAsync(string htmlTemplateKey, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var raw = await _db.StringGetAsync(htmlTemplateKey);
        if (raw.IsNullOrEmpty)
        {
            return null;
        }

        var template = JsonSerializer.Deserialize<CachedCampaignTemplate>((string)raw!, JsonOptions);
        return template?.HtmlTemplate;
    }

    public async Task<CachedCampaignMetadata?> GetCampaignMetadataAsync(
        string metadataKey, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var raw = await _db.StringGetAsync(metadataKey);
        if (raw.IsNullOrEmpty)
        {
            return null;
        }

        return JsonSerializer.Deserialize<CachedCampaignMetadata>((string)raw!, JsonOptions);
    }

    public async Task<IReadOnlyList<ExtractedLink>?> GetExtractedLinksAsync(
        string linksKey, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var raw = await _db.StringGetAsync(linksKey);
        if (raw.IsNullOrEmpty)
        {
            return null;
        }

        return JsonSerializer.Deserialize<List<ExtractedLink>>((string)raw!, JsonOptions);
    }

    public async Task DeleteCampaignCacheAsync(
        string contactsKey, string pendingKey, string htmlTemplateKey,
        string metadataKey, string linksKey, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        // Delete pendingKey immediately so no further batches are claimed.
        await _db.KeyDeleteAsync(pendingKey);

        // At 100k simulated speed, EmailSendingService finishes in seconds.
        // If contactsKey were deleted immediately, AnalyticsService would fail
        // while still streaming recipients via PostgreSQL COPY "CampaignRecipients".
        // Setting a 1-hour expiration TTL allows downstream consumers to finish safely
        // while guaranteeing Redis memory is eventually reclaimed.
        var batch = _db.CreateBatch();
        var ttl = TimeSpan.FromHours(1);
        var expireTasks = new[]
        {
            batch.KeyExpireAsync(contactsKey, ttl),
            batch.KeyExpireAsync(htmlTemplateKey, ttl),
            batch.KeyExpireAsync(metadataKey, ttl),
            batch.KeyExpireAsync(linksKey, ttl)
        };
        batch.Execute();
        await Task.WhenAll(expireTasks);
    }
}
