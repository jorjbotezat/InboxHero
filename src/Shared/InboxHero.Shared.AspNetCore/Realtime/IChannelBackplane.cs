namespace InboxHero.Shared.Realtime;

/// <summary>
/// Distributed pub/sub backplane for fanning out <see cref="ChannelSubscriberHub{TKey, TItem}"/> messages across replicas.
/// </summary>
public interface IChannelBackplane<TKey, TItem> : IDisposable
    where TKey : notnull
{
    void EnsureSubscribed(TKey key, Action<TItem> onMessage);

    void Unsubscribe(TKey key);

    void Publish(TKey key, TItem item);
}
