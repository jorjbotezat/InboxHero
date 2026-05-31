using Azure.Storage.Blobs;

namespace InboxHero.ContactManagementApi.Infrastructure.BlobStorage;

public sealed class ImportBlobStorage(BlobServiceClient blobServiceClient) : IImportBlobStorage
{
    private readonly BlobContainerClient _container = blobServiceClient.GetBlobContainerClient(ResourceNames.ImportBlobContainer);

    public async Task<string> UploadFileAsync(Guid tenantId, string fileName, Stream content, CancellationToken cancellationToken = default)
    {
        await _container.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
        var blobPath = $"{tenantId}/{Guid.CreateVersion7()}/{fileName}";
        await _container.GetBlobClient(blobPath).UploadAsync(content, overwrite: true, cancellationToken: cancellationToken);
        return blobPath;
    }

    public async Task<Stream> DownloadFileAsync(string blobPath, CancellationToken cancellationToken = default)
    {
        var response = await _container.GetBlobClient(blobPath).DownloadStreamingAsync(cancellationToken: cancellationToken);
        return response.Value.Content;
    }

    public async Task<string> UploadErrorReportAsync(Guid tenantId, Guid jobId, byte[] content, CancellationToken cancellationToken = default)
    {
        await _container.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
        var blobPath = $"{tenantId}/errors/{jobId}.csv";
        using var ms = new MemoryStream(content);
        await _container.GetBlobClient(blobPath).UploadAsync(ms, overwrite: true, cancellationToken: cancellationToken);
        return blobPath;
    }
}
