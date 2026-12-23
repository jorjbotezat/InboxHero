namespace InboxHero.EmailSendingService.Infrastructure;

public sealed class RedisContactRepository(IConnectionMultiplexer redis) : IRedisContactRepository
{
    private readonly IDatabase _db = redis.GetDatabase();

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static string GetInFlightKey(string pendingKey) => $"{pendingKey}:inflight";

    private const string ClaimBatchLuaScript = """
        local claimed = redis.call('SPOP', KEYS[1], tonumber(ARGV[1]))
        if claimed and #claimed > 0 then
            for i = 1, #claimed, 500 do
                local chunk = {}
                for j = i, math.min(i + 499, #claimed) do
                    chunk[#chunk + 1] = claimed[j]
                end
                redis.call('SADD', KEYS[2], unpack(chunk))
            end
            redis.call('EXPIRE', KEYS[2], 86400)
            return claimed
        end
        return {}
        """;

    private const string RequeueInFlightLuaScript = """
        if redis.call('EXISTS', KEYS[2]) == 0 then
            return 0
        end
        local count = redis.call('SCARD', KEYS[2])
        if count > 0 then
            redis.call('SUNIONSTORE', KEYS[1], KEYS[1], KEYS[2])
        end
        redis.call('DEL', KEYS[2])
        return count
        """;

    public async Task<IReadOnlyList<ContactSearchDocument>> ClaimNextBatchAsync(
        string contactsKey, string pendingKey, int batchSize, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var result = await _db.ScriptEvaluateAsync(
            ClaimBatchLuaScript,
            [(RedisKey)pendingKey, (RedisKey)GetInFlightKey(pendingKey)],
            [(RedisValue)batchSize]);

        var claimed = (RedisValue[]?)result ?? [];
        if (claimed.Length == 0)
        {
            return [];
        }

        // Use native HMGET in a single Redis command/round-trip instead of 1,000 pipelined HGET commands
        var rawValues = await _db.HashGetAsync(contactsKey, claimed);

        List<ContactSearchDocument> contacts = [with(capacity: rawValues.Length)];
        List<RedisValue>? unresolvableIds = null;
        for (var i = 0; i < rawValues.Length; i++)
        {
            var value = rawValues[i];
            if (!value.IsNullOrEmpty && (string?)value is { } json)
            {
                var doc = JsonSerializer.Deserialize<ContactSearchDocument>(json, JsonOptions);
                if (doc is not null)
                {
                    contacts.Add(doc);
                    continue;
                }
            }

            unresolvableIds ??= [];
            unresolvableIds.Add(claimed[i]);
        }

        if (unresolvableIds is { Count: > 0 })
        {
            await _db.SetRemoveAsync(GetInFlightKey(pendingKey), [.. unresolvableIds]);
        }

        return contacts;
    }

    public async Task AcknowledgeContactsAsync(
        string pendingKey, IReadOnlyCollection<Guid> contactIds, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (contactIds.Count == 0)
        {
            return;
        }

        var values = contactIds.Select(id => (RedisValue)id.ToString()).ToArray();
        await _db.SetRemoveAsync(GetInFlightKey(pendingKey), values);
    }

    public async Task<long> RequeueInFlightContactsAsync(string pendingKey, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var result = await _db.ScriptEvaluateAsync(
            RequeueInFlightLuaScript,
            [(RedisKey)pendingKey, (RedisKey)GetInFlightKey(pendingKey)]);

        return (long)result;
    }

    public async Task<string?> GetHtmlTemplateAsync(string htmlTemplateKey, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var raw = await _db.StringGetAsync(htmlTemplateKey);
        if (raw.IsNullOrEmpty || (string?)raw is not { } json)
        {
            return null;
        }

        var template = JsonSerializer.Deserialize<CachedCampaignTemplate>(json, JsonOptions);
        return template?.HtmlTemplate;
    }

    public async Task<CachedCampaignMetadata?> GetCampaignMetadataAsync(
        string metadataKey, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var raw = await _db.StringGetAsync(metadataKey);
        if (raw.IsNullOrEmpty || (string?)raw is not { } json)
        {
            return null;
        }

        return JsonSerializer.Deserialize<CachedCampaignMetadata>(json, JsonOptions);
    }

    public async Task<IReadOnlyList<ExtractedLink>?> GetExtractedLinksAsync(
        string linksKey, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var raw = await _db.StringGetAsync(linksKey);
        if (raw.IsNullOrEmpty || (string?)raw is not { } json)
        {
            return null;
        }

        return JsonSerializer.Deserialize<List<ExtractedLink>>(json, JsonOptions);
    }

    public async Task DeleteCampaignCacheAsync(
        string contactsKey, string pendingKey, string htmlTemplateKey,
        string metadataKey, string linksKey, string? segmentedKey = null,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        // Delete pendingKey and its in-flight Set immediately so no further batches are claimed.
        await _db.KeyDeleteAsync(pendingKey);
        await _db.KeyDeleteAsync(GetInFlightKey(pendingKey));

        // At 100k simulated speed, EmailSendingService finishes in seconds.
        // If contactsKey were deleted immediately, AnalyticsService would fail
        // while still streaming recipients via PostgreSQL COPY "CampaignRecipients".
        // Setting a 1-hour expiration TTL allows downstream consumers (and concurrent
        // campaigns sharing segmentedKey) to finish safely while guaranteeing Redis
        // memory is eventually reclaimed.
        var batch = _db.CreateBatch();
        var ttl = TimeSpan.FromHours(1);
        List<Task<bool>> expireTasks =
        [
            batch.KeyExpireAsync(contactsKey, ttl),
            batch.KeyExpireAsync(htmlTemplateKey, ttl),
            batch.KeyExpireAsync(metadataKey, ttl),
            batch.KeyExpireAsync(linksKey, ttl)
        ];

        if (!string.IsNullOrWhiteSpace(segmentedKey))
        {
            expireTasks.Add(batch.KeyExpireAsync(segmentedKey, ttl));
        }

        batch.Execute();
        await Task.WhenAll(expireTasks);
    }

    public async Task<IReadOnlyList<JourneyBatchContactItem>> ClaimNextJourneyBatchAsync(
        string contactsKey, string pendingKey, int batchSize, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var result = await _db.ScriptEvaluateAsync(
            ClaimBatchLuaScript,
            [(RedisKey)pendingKey, (RedisKey)GetInFlightKey(pendingKey)],
            [(RedisValue)batchSize]);

        var claimed = (RedisValue[]?)result ?? [];
        if (claimed.Length == 0)
        {
            return [];
        }

        var rawValues = await _db.HashGetAsync(contactsKey, claimed);
        List<JourneyBatchContactItem> items = [with(capacity: rawValues.Length)];
        List<RedisValue>? unresolvableIds = null;

        for (var i = 0; i < rawValues.Length; i++)
        {
            var value = rawValues[i];
            if (!value.IsNullOrEmpty && (string?)value is { } json)
            {
                var item = JsonSerializer.Deserialize<JourneyBatchContactItem>(json, JsonOptions);
                if (item is not null)
                {
                    items.Add(item);
                    continue;
                }
            }

            unresolvableIds ??= [];
            unresolvableIds.Add(claimed[i]);
        }

        if (unresolvableIds is { Count: > 0 })
        {
            await _db.SetRemoveAsync(GetInFlightKey(pendingKey), [.. unresolvableIds]);
        }

        return items;
    }

    public async Task DeleteJourneyBatchCacheAsync(
        string contactsKey, string pendingKey, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        await _db.KeyDeleteAsync(pendingKey);
        await _db.KeyDeleteAsync(GetInFlightKey(pendingKey));
        await _db.KeyDeleteAsync(contactsKey);
    }
}
