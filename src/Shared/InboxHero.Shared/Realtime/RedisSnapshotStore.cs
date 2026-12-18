namespace InboxHero.Shared.Realtime;

/// <summary>
/// Stores typed snapshots in Redis with TTL and falls back to a bounded FIFO/TTL in-memory store when Redis is unavailable.
/// </summary>
public sealed class RedisSnapshotStore<TKey, TSnapshot>
    where TKey : notnull
{
    private sealed class FallbackEntry(
        TSnapshot snapshot,
        DateTimeOffset expiresAt,
        LinkedListNode<TKey> node)
    {
        public TSnapshot Snapshot { get; set; } = snapshot;
        public DateTimeOffset ExpiresAt { get; set; } = expiresAt;
        public LinkedListNode<TKey> Node { get; } = node;
    }

    private readonly StackExchange.Redis.IDatabase? _redisDb;
    private readonly Func<TKey, string> _redisKeyFormatter;
    private readonly JsonTypeInfo<TSnapshot> _jsonTypeInfo;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _retention;
    private readonly int _maxInMemoryEntries;
    private readonly ILogger? _logger;
    private readonly Dictionary<TKey, FallbackEntry> _fallbackSnapshots = [];
    private readonly LinkedList<TKey> _fallbackOrder = [];
    private readonly Lock _fallbackLock = new();

    public RedisSnapshotStore(
        IConnectionMultiplexer? redis,
        Func<TKey, string> redisKeyFormatter,
        JsonTypeInfo<TSnapshot> jsonTypeInfo,
        TimeProvider? timeProvider = null,
        TimeSpan? retention = null,
        int maxInMemoryEntries = 10_000,
        ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(redisKeyFormatter);
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxInMemoryEntries);

        var effectiveRetention = retention ?? TimeSpan.FromHours(24);
        if (effectiveRetention <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(retention), "Retention must be greater than zero.");
        }

        _redisDb = redis?.GetDatabase();
        _redisKeyFormatter = redisKeyFormatter;
        _jsonTypeInfo = jsonTypeInfo;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _retention = effectiveRetention;
        _maxInMemoryEntries = maxInMemoryEntries;
        _logger = logger;
    }

    public void Save(TKey key, TSnapshot snapshot)
    {
        if (_redisDb is not null)
        {
            try
            {
                var payload = JsonSerializer.SerializeToUtf8Bytes(snapshot, _jsonTypeInfo);
                _redisDb.StringSet(_redisKeyFormatter(key), payload, new Expiration(_retention));
                return;
            }
            catch (RedisException ex)
            {
                _logger?.LogWarning(ex, "Redis write failed for key {RedisKey}; falling back to in-memory store.", _redisKeyFormatter(key));
            }
        }

        SetInMemory(key, snapshot);
    }

    public TSnapshot? Get(TKey key)
    {
        if (_redisDb is not null)
        {
            try
            {
                var value = _redisDb.StringGet(_redisKeyFormatter(key));
                if (value.HasValue)
                {
                    byte[]? bytes = value;
                    if (bytes is { Length: > 0 })
                    {
                        return JsonSerializer.Deserialize(bytes, _jsonTypeInfo);
                    }
                }
            }
            catch (RedisException ex)
            {
                _logger?.LogWarning(ex, "Redis read failed for key {RedisKey}; falling back to in-memory store.", _redisKeyFormatter(key));
            }
            catch (JsonException ex)
            {
                _logger?.LogWarning(ex, "Failed to deserialize snapshot for key {RedisKey} from Redis.", _redisKeyFormatter(key));
                return default;
            }
        }

        return GetInMemory(key);
    }

    private void SetInMemory(TKey key, TSnapshot snapshot)
    {
        var now = _timeProvider.GetUtcNow();
        var expiresAt = now.Add(_retention);

        lock (_fallbackLock)
        {
            if (_fallbackSnapshots.TryGetValue(key, out var existing))
            {
                existing.Snapshot = snapshot;
                existing.ExpiresAt = expiresAt;
                _fallbackOrder.Remove(existing.Node);
                _fallbackOrder.AddLast(existing.Node);
                return;
            }

            EvictExpiredLocked(now);
            while (_fallbackSnapshots.Count >= _maxInMemoryEntries && _fallbackOrder.First is { } oldest)
            {
                _fallbackOrder.RemoveFirst();
                _fallbackSnapshots.Remove(oldest.Value);
            }

            var node = _fallbackOrder.AddLast(key);
            _fallbackSnapshots[key] = new FallbackEntry(snapshot, expiresAt, node);
        }
    }

    private TSnapshot? GetInMemory(TKey key)
    {
        var now = _timeProvider.GetUtcNow();

        lock (_fallbackLock)
        {
            if (!_fallbackSnapshots.TryGetValue(key, out var entry))
            {
                return default;
            }

            if (entry.ExpiresAt < now)
            {
                _fallbackOrder.Remove(entry.Node);
                _fallbackSnapshots.Remove(key);
                return default;
            }

            return entry.Snapshot;
        }
    }

    private void EvictExpiredLocked(DateTimeOffset now)
    {
        while (_fallbackOrder.First is { } first &&
               _fallbackSnapshots.TryGetValue(first.Value, out var entry) &&
               entry.ExpiresAt < now)
        {
            _fallbackOrder.RemoveFirst();
            _fallbackSnapshots.Remove(first.Value);
        }
    }
}
