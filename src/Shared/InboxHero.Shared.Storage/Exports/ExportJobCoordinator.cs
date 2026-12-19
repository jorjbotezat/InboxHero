namespace InboxHero.Shared.Exports;

/// <summary>
/// Thread-safe coordinator backed by Redis (with bounded in-memory fallback) and <see cref="ChannelSubscriberHub{TKey, TItem}"/> for tracking export jobs and streaming SSE snapshots.
/// </summary>
public sealed class ExportJobCoordinator : IExportJobCoordinator, IDisposable
{
    public const string DefaultKeyPrefix = "default";
    public const int DefaultMaxInMemoryEntries = 10_000;
    public static readonly TimeSpan DefaultRetention = TimeSpan.FromHours(24);

    private readonly TimeProvider _timeProvider;
    private readonly RedisSnapshotStore<(Guid TenantId, Guid JobId), ExportJobSnapshot> _store;
    private readonly ChannelSubscriberHub<(Guid TenantId, Guid JobId), ExportJobSnapshot> _hub;

    public ExportJobCoordinator(
        TimeProvider? timeProvider = null,
        IConnectionMultiplexer? redis = null,
        string keyPrefix = DefaultKeyPrefix,
        TimeSpan? retention = null,
        int maxInMemoryEntries = DefaultMaxInMemoryEntries,
        ILogger<ExportJobCoordinator>? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyPrefix);

        _timeProvider = timeProvider ?? TimeProvider.System;
        var normalizedPrefix = keyPrefix.Trim().Trim(':').ToLowerInvariant();
        var effectiveRetention = retention ?? DefaultRetention;

        _store = new RedisSnapshotStore<(Guid TenantId, Guid JobId), ExportJobSnapshot>(
            redis,
            key => $"inboxhero:exports:{normalizedPrefix}:job:{key.TenantId:N}:{key.JobId:N}",
            SharedExportJsonContext.Default.ExportJobSnapshot,
            _timeProvider,
            effectiveRetention,
            maxInMemoryEntries,
            logger);

        IChannelBackplane<(Guid TenantId, Guid JobId), ExportJobSnapshot>? backplane = redis is not null
            ? new RedisChannelBackplane<(Guid TenantId, Guid JobId), ExportJobSnapshot>(
                redis,
                $"inboxhero:exports:{normalizedPrefix}",
                static key => $"{key.TenantId:N}:{key.JobId:N}",
                SharedExportJsonContext.Default.ExportJobSnapshot,
                logger)
            : null;

        _hub = new ChannelSubscriberHub<(Guid TenantId, Guid JobId), ExportJobSnapshot>(
            backplane: backplane,
            logger: logger);
    }

    public ExportJobSnapshot CreateJob(Guid tenantId, long? totalRows = null, Guid? jobId = null)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        }

        var effectiveJobId = jobId ?? Guid.NewGuid();
        if (effectiveJobId == Guid.Empty)
        {
            throw new ArgumentException("JobId cannot be empty.", nameof(jobId));
        }

        var snapshot = new ExportJobSnapshot(
            JobId: effectiveJobId,
            TenantId: tenantId,
            Status: ExportJobStatus.Queued,
            ProcessedRows: 0,
            TotalRows: totalRows,
            FileName: null,
            ContentType: null,
            FileSizeBytes: null,
            ErrorMessage: null,
            CreatedAt: _timeProvider.GetUtcNow(),
            CompletedAt: null,
            ExpiresAt: null,
            DownloadUrl: null);

        var key = (tenantId, effectiveJobId);
        _store.Save(key, snapshot);
        _hub.Publish(key, snapshot);
        return snapshot;
    }

    public ExportJobSnapshot? UpdateProgress(Guid tenantId, Guid jobId, long processedRows, long? totalRows = null) =>
        UpdateSnapshot(tenantId, jobId, existing => existing with
        {
            Status = ExportJobStatus.Processing,
            ProcessedRows = Math.Max(0, processedRows),
            TotalRows = totalRows ?? existing.TotalRows
        });

    public ExportJobSnapshot? MarkCompleted(
        Guid tenantId,
        Guid jobId,
        string fileName,
        string contentType,
        long fileSizeBytes,
        string downloadUrl,
        DateTimeOffset expiresAt,
        long? processedRows = null)
    {
        var now = _timeProvider.GetUtcNow();
        return UpdateSnapshot(tenantId, jobId, existing => existing with
        {
            Status = ExportJobStatus.Completed,
            ProcessedRows = processedRows ?? existing.ProcessedRows,
            FileName = fileName,
            ContentType = contentType,
            FileSizeBytes = fileSizeBytes,
            DownloadUrl = downloadUrl,
            ErrorMessage = null,
            CompletedAt = now,
            ExpiresAt = expiresAt
        });
    }

    public ExportJobSnapshot? MarkFailed(Guid tenantId, Guid jobId, string errorMessage)
    {
        var now = _timeProvider.GetUtcNow();
        return UpdateSnapshot(tenantId, jobId, existing => existing with
        {
            Status = ExportJobStatus.Failed,
            ErrorMessage = errorMessage,
            CompletedAt = now
        });
    }

    public ExportJobSnapshot? GetSnapshot(Guid tenantId, Guid jobId)
    {
        var key = (tenantId, jobId);
        var snapshot = _store.Get(key);
        if (snapshot is null)
        {
            return null;
        }

        if (snapshot.Status == ExportJobStatus.Completed &&
            snapshot.ExpiresAt.HasValue &&
            snapshot.ExpiresAt.Value <= _timeProvider.GetUtcNow())
        {
            var expired = snapshot with { Status = ExportJobStatus.Expired };
            _store.Save(key, expired);
            return expired;
        }

        return snapshot;
    }

    public IAsyncEnumerable<ExportJobSnapshot> SubscribeAsync(
        Guid tenantId,
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var key = (tenantId, jobId);
        var stream = _hub.SubscribeAsync(key, cancellationToken);
        var initial = GetSnapshot(tenantId, jobId);

        return StreamSnapshotsAsync(initial, stream, cancellationToken);
    }

    public void Dispose() => _hub.Dispose();

    private ExportJobSnapshot? UpdateSnapshot(
        Guid tenantId,
        Guid jobId,
        Func<ExportJobSnapshot, ExportJobSnapshot> updater)
    {
        var key = (tenantId, jobId);
        var current = _store.Get(key);
        if (current is null)
        {
            return null;
        }

        var updated = updater(current);
        _store.Save(key, updated);
        _hub.Publish(key, updated);
        return updated;
    }

    private static async IAsyncEnumerable<ExportJobSnapshot> StreamSnapshotsAsync(
        ExportJobSnapshot? initial,
        IAsyncEnumerable<ExportJobSnapshot> stream,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (initial is not null)
        {
            yield return initial;
            if (IsTerminal(initial.Status))
            {
                yield break;
            }
        }

        await foreach (var snapshot in stream.WithCancellation(cancellationToken))
        {
            yield return snapshot;
            if (IsTerminal(snapshot.Status))
            {
                yield break;
            }
        }
    }

    private static bool IsTerminal(ExportJobStatus status) =>
        status is ExportJobStatus.Completed or ExportJobStatus.Failed or ExportJobStatus.Expired;
}
