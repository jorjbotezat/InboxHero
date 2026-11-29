using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

using InboxHero.Shared.Realtime;

namespace InboxHero.Shared.Exports;

/// <summary>
/// Thread-safe coordinator backed by <see cref="ChannelSubscriberHub{TKey, TItem}"/> for tracking export jobs and streaming SSE snapshots.
/// </summary>
public sealed class ExportJobCoordinator(TimeProvider? timeProvider = null) : IExportJobCoordinator
{
    private readonly ConcurrentDictionary<(Guid TenantId, Guid JobId), ExportJobSnapshot> _snapshots = new();
    private readonly ChannelSubscriberHub<(Guid TenantId, Guid JobId), ExportJobSnapshot> _hub = new();
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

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
        _snapshots[key] = snapshot;
        _hub.Publish(key, snapshot);
        return snapshot;
    }

    public ExportJobSnapshot? UpdateProgress(Guid tenantId, Guid jobId, long processedRows, long? totalRows = null)
    {
        return UpdateSnapshot(tenantId, jobId, existing => existing with
        {
            Status = ExportJobStatus.Processing,
            ProcessedRows = Math.Max(0, processedRows),
            TotalRows = totalRows ?? existing.TotalRows
        });
    }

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
        if (!_snapshots.TryGetValue(key, out var snapshot))
        {
            return null;
        }

        if (snapshot.Status == ExportJobStatus.Completed &&
            snapshot.ExpiresAt.HasValue &&
            snapshot.ExpiresAt.Value <= _timeProvider.GetUtcNow())
        {
            var expired = snapshot with { Status = ExportJobStatus.Expired };
            _snapshots[key] = expired;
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

    private ExportJobSnapshot? UpdateSnapshot(
        Guid tenantId,
        Guid jobId,
        Func<ExportJobSnapshot, ExportJobSnapshot> updater)
    {
        var key = (tenantId, jobId);
        while (_snapshots.TryGetValue(key, out var current))
        {
            var updated = updater(current);
            if (_snapshots.TryUpdate(key, updated, current))
            {
                _hub.Publish(key, updated);
                return updated;
            }
        }

        return null;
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
