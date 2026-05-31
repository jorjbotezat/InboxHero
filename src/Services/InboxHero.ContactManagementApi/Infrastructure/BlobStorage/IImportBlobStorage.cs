namespace InboxHero.ContactManagementApi.Infrastructure.BlobStorage;

public interface IImportBlobStorage
{
    Task<string> UploadFileAsync(Guid tenantId, string fileName, Stream content, CancellationToken cancellationToken = default);
    Task<Stream> DownloadFileAsync(string blobPath, CancellationToken cancellationToken = default);
    Task<string> UploadErrorReportAsync(Guid tenantId, Guid jobId, byte[] content, CancellationToken cancellationToken = default);
}
