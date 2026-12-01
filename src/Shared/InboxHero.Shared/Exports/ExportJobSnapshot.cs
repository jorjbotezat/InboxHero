namespace InboxHero.Shared.Exports;

/// <summary>
/// Immutable point-in-time snapshot of an asynchronous export job.
/// </summary>
public sealed record ExportJobSnapshot(
    Guid JobId,
    Guid TenantId,
    ExportJobStatus Status,
    long ProcessedRows,
    long? TotalRows,
    string? FileName,
    string? ContentType,
    long? FileSizeBytes,
    string? ErrorMessage,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? ExpiresAt,
    string? DownloadUrl);
