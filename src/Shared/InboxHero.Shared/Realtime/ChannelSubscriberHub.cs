using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace InboxHero.Shared.Realtime;

/// <summary>
/// Thread-safe bounded-channel pub/sub hub for SSE fan-out streams keyed by <typeparamref name="TKey"/>.
/// </summary>
public sealed class ChannelSubscriberHub<TKey, TItem>(int capacity = 128, bool removeEmptyKey = true)
    where TKey : notnull
{
    private readonly ConcurrentDictionary<TKey, ConcurrentDictionary<Guid, Channel<TItem>>> _subscribers = new();

    public bool HasSubscribers(TKey key) =>
        _subscribers.TryGetValue(key, out var subs) && !subs.IsEmpty;

    public void Publish(TKey key, TItem item)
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

    public IAsyncEnumerable<TItem> SubscribeAsync(TKey key, CancellationToken cancellationToken)
    {
        var channel = Channel.CreateBounded<TItem>(
            new BoundedChannelOptions(capacity) { FullMode = BoundedChannelFullMode.DropOldest });

        var subId = Guid.NewGuid();
        var subs = _subscribers.GetOrAdd(key, _ => new());
        subs[subId] = channel;

        return ReadChannelAsync(channel, subId, key, subs, cancellationToken);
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
            subs.TryRemove(subId, out _);
            if (removeEmptyKey && subs.IsEmpty)
            {
                _subscribers.TryRemove(key, out _);
            }

            channel.Writer.TryComplete();
        }
    }
}
