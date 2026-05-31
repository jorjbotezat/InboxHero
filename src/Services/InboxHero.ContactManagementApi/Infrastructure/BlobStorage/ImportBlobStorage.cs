using System.Text.RegularExpressions;
using Azure.Storage.Blobs;

namespace InboxHero.ContactManagementApi.Infrastructure.BlobStorage;

public sealed class ImportBlobStorage(BlobServiceClient blobServiceClient) : IImportBlobStorage
{
    private readonly BlobContainerClient _container = blobServiceClient.GetBlobContainerClient(ResourceNames.ImportBlobContainer);

    /// <summary>
    /// Strips path components and replaces any character that is not alphanumeric, a dash,
    /// an underscore, or a single dot with an underscore to prevent blob path traversal.
    /// </summary>
    private static string SanitizeFileName(string fileName)
    {
        // Take only the leaf filename — eliminates "../" segments
        var baseName = Path.GetFileName(fileName);

        // Replace anything that isn't word-chars, dash, or dot
        var sanitized = Regex.Replace(baseName, @"[^\w\-.]", "_");

        // Collapse consecutive dots (prevents tricks like "foo..csv")
        sanitized = Regex.Replace(sanitized, @"\.{2,}", ".");

        return string.IsNullOrWhiteSpace(sanitized) ? "upload.csv" : sanitized;
    }

    public async Task<string> UploadFileAsync(Guid tenantId, string fileName, Stream content, CancellationToken cancellationToken = default)
    {
        await _container.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
        var safeName = SanitizeFileName(fileName);
        var blobPath = $"{tenantId}/{Guid.CreateVersion7()}/{safeName}";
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
