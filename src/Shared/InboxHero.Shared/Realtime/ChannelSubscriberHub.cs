namespace InboxHero.Shared.Realtime;

/// <summary>
/// Thread-safe bounded-channel pub/sub hub for SSE fan-out streams keyed by <typeparamref name="TKey"/>.
/// </summary>
public sealed class ChannelSubscriberHub<TKey, TItem>(
    int capacity = 128,
    bool removeEmptyKey = true,
    IChannelBackplane<TKey, TItem>? backplane = null,
    ILogger? logger = null) : IDisposable
    where TKey : notnull
{
    private readonly ConcurrentDictionary<TKey, ConcurrentDictionary<Guid, Channel<TItem>>> _subscribers = new();
    private readonly Lock _bucketLock = new();

    public bool HasSubscribers(TKey key) =>
        _subscribers.TryGetValue(key, out var subs) && !subs.IsEmpty;

    public void Publish(TKey key, TItem item)
    {
        if (backplane is not null)
        {
            try
            {
                backplane.Publish(key, item);
                return;
            }
            catch (RedisException ex)
            {
                logger?.LogWarning(ex, "Redis backplane publish failed for key {Key}; falling back to local delivery.", key);
            }
        }

        PublishLocal(key, item);
    }

    public IAsyncEnumerable<TItem> SubscribeAsync(TKey key, CancellationToken cancellationToken)
    {
        var channel = Channel.CreateBounded<TItem>(
            new BoundedChannelOptions(capacity) { FullMode = BoundedChannelFullMode.DropOldest });

        var subId = Guid.NewGuid();
        ConcurrentDictionary<Guid, Channel<TItem>> subs;

        lock (_bucketLock)
        {
            subs = _subscribers.GetOrAdd(key, _ => new());
            subs[subId] = channel;
        }

        backplane?.EnsureSubscribed(key, item => PublishLocal(key, item));

        return ReadChannelAsync(channel, subId, key, subs, cancellationToken);
    }

    public void Dispose() => backplane?.Dispose();

    private void PublishLocal(TKey key, TItem item)
    {
        if (!_subscribers.TryGetValue(key, out var subs))
        {
            return;
        }

        foreach (var channel in subs.Values)
        {
            channel.Writer.TryWrite(item);
        }
    }

    private async IAsyncEnumerable<TItem> ReadChannelAsync(
        Channel<TItem> channel,
        Guid subId,
        TKey key,
        ConcurrentDictionary<Guid, Channel<TItem>> subs,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                TItem item;
                try
                {
                    if (!await channel.Reader.WaitToReadAsync(cancellationToken))
                    {
                        break;
                    }

                    if (!channel.Reader.TryRead(out item!))
                    {
                        continue;
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                yield return item;
            }
        }
        finally
        {
            lock (_bucketLock)
            {
                subs.TryRemove(subId, out _);
                if (removeEmptyKey && subs.IsEmpty)
                {
                    _subscribers.TryRemove(key, out _);
                }
            }

            backplane?.Unsubscribe(key);
            channel.Writer.TryComplete();
        }
    }
}
