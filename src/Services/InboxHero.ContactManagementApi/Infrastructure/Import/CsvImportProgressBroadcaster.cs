using System.Collections.Concurrent;

using InboxHero.ContactManagementApi.Features.Contacts.Import.StreamProgress;
using InboxHero.Shared.Realtime;

namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public sealed class CsvImportProgressBroadcaster : ICsvImportProgressBroadcaster
{
    private readonly ChannelSubscriberHub<(Guid TenantId, Guid JobId), CsvImportProgressResponse> _subscribers = new(128);
    private readonly ConcurrentDictionary<(Guid TenantId, Guid JobId), CsvImportProgressResponse> _latestSnapshots = new();

    public void Publish(CsvImportProgressResponse progress)
    {
        var key = (progress.TenantId, progress.JobId);
        _latestSnapshots[key] = progress;
        _subscribers.Publish(key, progress);
    }

    public CsvImportProgressResponse? GetLatest(Guid tenantId, Guid jobId) =>
        _latestSnapshots.TryGetValue((tenantId, jobId), out var snapshot) ? snapshot : null;

    public IAsyncEnumerable<CsvImportProgressResponse> SubscribeAsync(
        Guid tenantId,
        Guid jobId,
        CancellationToken cancellationToken) =>
        _subscribers.SubscribeAsync((tenantId, jobId), cancellationToken);
}
