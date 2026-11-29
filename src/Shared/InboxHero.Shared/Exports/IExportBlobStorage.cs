namespace InboxHero.Shared.Exports;

/// <summary>
/// Abstraction over Azure Blob Storage for persisting and expiring generated export files.
/// </summary>
public interface IExportBlobStorage
{
    string BuildBlobPath(Guid tenantId, Guid jobId, string fileName);

    Task<Stream> OpenWriteAsync(
        Guid tenantId,
        Guid jobId,
        string fileName,
        string contentType,
        TimeSpan? retention = null,
        CancellationToken cancellationToken = default);

    Task UploadFileAsync(
        Guid tenantId,
        Guid jobId,
        string fileName,
        string contentType,
        Stream content,
        TimeSpan? retention = null,
        CancellationToken cancellationToken = default);

    Task<Stream?> OpenReadAsync(
        Guid tenantId,
        Guid jobId,
        string fileName,
        CancellationToken cancellationToken = default);

    Task<Stream?> OpenReadAsync(
        string area,
        Guid tenantId,
        Guid jobId,
        string fileName,
        CancellationToken cancellationToken = default);

    Task<int> DeleteExpiredBlobsAsync(CancellationToken cancellationToken = default);
}
