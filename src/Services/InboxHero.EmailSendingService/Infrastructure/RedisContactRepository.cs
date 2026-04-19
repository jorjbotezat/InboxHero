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

        // Pipeline all HGET calls in a single round-trip
        var batch = _db.CreateBatch();
        var hashTasks = claimed
            .Select(id => batch.HashGetAsync(contactsKey, id))
            .ToArray();
        batch.Execute();

        var rawValues = await Task.WhenAll(hashTasks);

        var contacts = new List<ContactSearchDocument>(rawValues.Length);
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
        await _db.KeyDeleteAsync([
            contactsKey,
            pendingKey,
            htmlTemplateKey,
            metadataKey,
            linksKey,
        ]);
    }
}
