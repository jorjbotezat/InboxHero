namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public sealed class CsvImportProgressBroadcaster : ICsvImportProgressBroadcaster, IDisposable
{
    public const int DefaultMaxInMemoryEntries = 5_000;
    public static readonly TimeSpan DefaultRetention = TimeSpan.FromHours(24);

    private readonly RedisSnapshotStore<(Guid TenantId, Guid JobId), CsvImportProgressResponse> _store;
    private readonly ChannelSubscriberHub<(Guid TenantId, Guid JobId), CsvImportProgressResponse> _subscribers;

    public CsvImportProgressBroadcaster(
        IConnectionMultiplexer? redis = null,
        TimeProvider? timeProvider = null,
        TimeSpan? retention = null,
        int maxInMemoryEntries = DefaultMaxInMemoryEntries,
        ILogger<CsvImportProgressBroadcaster>? logger = null)
    {
        _store = new RedisSnapshotStore<(Guid TenantId, Guid JobId), CsvImportProgressResponse>(
            redis,
            static key => $"inboxhero:imports:progress:job:{key.TenantId:N}:{key.JobId:N}",
            ContactManagementJsonContext.Default.CsvImportProgressResponse,
            timeProvider,
            retention ?? DefaultRetention,
            maxInMemoryEntries,
            logger);

        IChannelBackplane<(Guid TenantId, Guid JobId), CsvImportProgressResponse>? backplane = redis is not null
            ? new RedisChannelBackplane<(Guid TenantId, Guid JobId), CsvImportProgressResponse>(
                redis,
                "inboxhero:imports:progress",
                static key => $"{key.TenantId:N}:{key.JobId:N}",
                ContactManagementJsonContext.Default.CsvImportProgressResponse,
                logger)
            : null;

        _subscribers = new ChannelSubscriberHub<(Guid TenantId, Guid JobId), CsvImportProgressResponse>(
            capacity: 128,
            backplane: backplane,
            logger: logger);
    }

    public void Publish(CsvImportProgressResponse progress)
    {
        var key = (progress.TenantId, progress.JobId);
        _store.Save(key, progress);
        _subscribers.Publish(key, progress);
    }

    public CsvImportProgressResponse? GetLatest(Guid tenantId, Guid jobId) =>
        _store.Get((tenantId, jobId));

    public IAsyncEnumerable<CsvImportProgressResponse> SubscribeAsync(
        Guid tenantId,
        Guid jobId,
        CancellationToken cancellationToken) =>
        _subscribers.SubscribeAsync((tenantId, jobId), cancellationToken);

    public void Dispose() => _subscribers.Dispose();
}
