using System.Collections.Concurrent;

namespace InboxHero.Shared.Kafka;

/// <summary>
/// In-memory idempotency store that tracks recently processed message IDs
/// to prevent duplicate handling after Kafka rebalances or offset commit failures.
/// Entries expire after the configured TTL to bound memory usage.
/// Eviction is throttled to run at most once per minute.
/// </summary>
public sealed class IdempotencyStore(TimeSpan? ttl = null)
{
    private static readonly TimeSpan DefaultTtl = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan EvictionInterval = TimeSpan.FromMinutes(1);
    private readonly TimeSpan _ttl = ttl ?? DefaultTtl;
    private readonly ConcurrentDictionary<string, DateTime> _processed = new();
    private DateTime _lastEviction = DateTime.UtcNow;

    public bool HasBeenProcessed(string messageId)
    {
        EvictIfDue();
        return _processed.ContainsKey(messageId);
    }

    public void MarkProcessed(string messageId)
    {
        _processed[messageId] = DateTime.UtcNow;
    }

    private void EvictIfDue()
    {
        var now = DateTime.UtcNow;
        if (now - _lastEviction < EvictionInterval)
        {
            return;
        }

        _lastEviction = now;
        var cutoff = now - _ttl;
        foreach (var kvp in _processed)
        {
            if (kvp.Value < cutoff)
            {
                _processed.TryRemove(kvp.Key, out _);
            }
        }
    }
}
