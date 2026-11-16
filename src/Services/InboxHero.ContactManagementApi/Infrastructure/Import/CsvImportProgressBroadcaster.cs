using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using InboxHero.ContactManagementApi.Features.Contacts.Import.StreamProgress;

namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public sealed class CsvImportProgressBroadcaster : ICsvImportProgressBroadcaster
{
    private readonly ConcurrentDictionary<(Guid TenantId, Guid JobId), ConcurrentDictionary<Guid, Channel<CsvImportProgressResponse>>> _subscribers = new();
    private readonly ConcurrentDictionary<(Guid TenantId, Guid JobId), CsvImportProgressResponse> _latestSnapshots = new();

    public void Publish(CsvImportProgressResponse progress)
    {
        var key = (progress.TenantId, progress.JobId);
        _latestSnapshots[key] = progress;

        if (_subscribers.TryGetValue(key, out var subs))
        {
            foreach (var channel in subs.Values)
            {
                channel.Writer.TryWrite(progress);
            }
        }
    }

    public CsvImportProgressResponse? GetLatest(Guid tenantId, Guid jobId) =>
        _latestSnapshots.TryGetValue((tenantId, jobId), out var snapshot) ? snapshot : null;

    public IAsyncEnumerable<CsvImportProgressResponse> SubscribeAsync(
        Guid tenantId,
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var channel = Channel.CreateBounded<CsvImportProgressResponse>(
            new BoundedChannelOptions(128) { FullMode = BoundedChannelFullMode.DropOldest });

        var subId = Guid.NewGuid();
        var key = (tenantId, jobId);
        var subs = _subscribers.GetOrAdd(key, _ => new());
        subs[subId] = channel;

        return ReadChannelAsync(channel, subId, key, subs, cancellationToken);
    }

    private async IAsyncEnumerable<CsvImportProgressResponse> ReadChannelAsync(
        Channel<CsvImportProgressResponse> channel,
        Guid subId,
        (Guid TenantId, Guid JobId) key,
        ConcurrentDictionary<Guid, Channel<CsvImportProgressResponse>> subs,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                CsvImportProgressResponse item;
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
            if (subs.IsEmpty)
            {
                _subscribers.TryRemove(key, out _);
            }

            channel.Writer.TryComplete();
        }
    }
}
