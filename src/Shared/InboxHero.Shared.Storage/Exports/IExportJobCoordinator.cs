namespace InboxHero.Shared.Exports;

/// <summary>
/// Coordinates in-memory export job state and real-time SSE progress fan-out.
/// </summary>
public interface IExportJobCoordinator
{
    ExportJobSnapshot CreateJob(Guid tenantId, long? totalRows = null, Guid? jobId = null);

    ExportJobSnapshot? UpdateProgress(Guid tenantId, Guid jobId, long processedRows, long? totalRows = null);

    ExportJobSnapshot? MarkCompleted(
        Guid tenantId,
        Guid jobId,
        string fileName,
        string contentType,
        long fileSizeBytes,
        string downloadUrl,
        DateTimeOffset expiresAt,
        long? processedRows = null);

    ExportJobSnapshot? MarkFailed(Guid tenantId, Guid jobId, string errorMessage);

    ExportJobSnapshot? GetSnapshot(Guid tenantId, Guid jobId);

    IAsyncEnumerable<ExportJobSnapshot> SubscribeAsync(
        Guid tenantId,
        Guid jobId,
        CancellationToken cancellationToken);
}
