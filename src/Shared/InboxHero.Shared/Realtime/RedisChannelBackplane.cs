namespace InboxHero.Shared.Realtime;

/// <summary>
/// StackExchange.Redis pub/sub implementation of <see cref="IChannelBackplane{TKey, TItem}"/> with ref-counted key subscriptions.
/// </summary>
public sealed class RedisChannelBackplane<TKey, TItem> : IChannelBackplane<TKey, TItem>
    where TKey : notnull
{
    private sealed class SubscriptionEntry(RedisChannel channel, Action<RedisChannel, RedisValue> handler)
    {
        public RedisChannel Channel { get; } = channel;
        public Action<RedisChannel, RedisValue> Handler { get; } = handler;
        public int RefCount { get; set; } = 1;
    }

    private readonly ISubscriber _subscriber;
    private readonly string _channelPrefix;
    private readonly Func<TKey, string> _keyFormatter;
    private readonly JsonTypeInfo<TItem> _jsonTypeInfo;
    private readonly ILogger? _logger;
    private readonly Lock _lock = new();
    private readonly Dictionary<TKey, SubscriptionEntry> _subscriptions = [];
    private bool _disposed;

    public RedisChannelBackplane(
        IConnectionMultiplexer redis,
        string channelPrefix,
        Func<TKey, string> keyFormatter,
        JsonTypeInfo<TItem> jsonTypeInfo,
        ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(redis);
        ArgumentException.ThrowIfNullOrWhiteSpace(channelPrefix);
        ArgumentNullException.ThrowIfNull(keyFormatter);
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);

        _subscriber = redis.GetSubscriber();
        _channelPrefix = channelPrefix;
        _keyFormatter = keyFormatter;
        _jsonTypeInfo = jsonTypeInfo;
        _logger = logger;
    }

    public void EnsureSubscribed(TKey key, Action<TItem> onMessage)
    {
        ArgumentNullException.ThrowIfNull(onMessage);

        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            if (_subscriptions.TryGetValue(key, out var existing))
            {
                existing.RefCount++;
                return;
            }

            var channel = CreateChannel(key);
            void Handler(RedisChannel _, RedisValue value) => HandleMessage(key, value, onMessage);

            try
            {
                _subscriber.Subscribe(channel, Handler);
                _subscriptions[key] = new SubscriptionEntry(channel, Handler);
            }
            catch (RedisException ex)
            {
                _logger?.LogWarning(ex, "Failed to subscribe to Redis channel {Channel}.", channel);
            }
        }
    }

    public void Unsubscribe(TKey key)
    {
        SubscriptionEntry entryToRemove;

        lock (_lock)
        {
            if (_disposed || !_subscriptions.TryGetValue(key, out var entry))
            {
                return;
            }

            entry.RefCount--;
            if (entry.RefCount > 0)
            {
                return;
            }

            _subscriptions.Remove(key);
            entryToRemove = entry;
        }

        TryUnsubscribe(entryToRemove.Channel, entryToRemove.Handler);
    }

    public void Publish(TKey key, TItem item)
    {
        if (_disposed)
        {
            return;
        }

        var payload = JsonSerializer.SerializeToUtf8Bytes(item, _jsonTypeInfo);
        _subscriber.Publish(CreateChannel(key), payload);
    }

    public void Dispose()
    {
        List<SubscriptionEntry> entries;

        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            entries = [.. _subscriptions.Values];
            _subscriptions.Clear();
        }

        foreach (var entry in entries)
        {
            TryUnsubscribe(entry.Channel, entry.Handler);
        }
    }

    private RedisChannel CreateChannel(TKey key) =>
        RedisChannel.Literal($"{_channelPrefix}:{_keyFormatter(key)}");

    private void HandleMessage(TKey key, RedisValue value, Action<TItem> onMessage)
    {
        if (value.IsNullOrEmpty)
        {
            return;
        }

        try
        {
            byte[]? bytes = value;
            if (bytes is null || bytes.Length == 0)
            {
                return;
            }

            var item = JsonSerializer.Deserialize(bytes, _jsonTypeInfo);
            if (item is not null)
            {
                onMessage(item);
            }
        }
        catch (JsonException ex)
        {
            _logger?.LogWarning(
                ex,
                "Failed to deserialize Redis message for key {Key} on prefix {ChannelPrefix}.",
                _keyFormatter(key),
                _channelPrefix);
        }
    }

    private void TryUnsubscribe(RedisChannel channel, Action<RedisChannel, RedisValue> handler)
    {
        try
        {
            _subscriber.Unsubscribe(channel, handler);
        }
        catch (RedisException ex)
        {
            _logger?.LogWarning(ex, "Failed to unsubscribe from Redis channel {Channel}.", channel);
        }
    }
}
