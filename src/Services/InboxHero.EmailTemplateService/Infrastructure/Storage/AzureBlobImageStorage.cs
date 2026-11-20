using Azure.Storage.Blobs.Models;

namespace InboxHero.EmailTemplateService.Infrastructure.Storage;

public sealed class AzureBlobImageStorage(
    BlobServiceClient blobServiceClient,
    ILogger<AzureBlobImageStorage> logger) : IImageStorageService
{
    private const string ContainerName = "email-templates";

    /// <summary>
    /// Maps validated MIME types to safe file extensions.
    /// Extensions are derived from the server-validated content type, never from the
    /// client-supplied filename, to prevent storing blobs with executable extensions
    /// (e.g. .aspx, .php, .exe) that could be misinterpreted by CDNs or storage proxies.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> MimeToExtension =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["image/jpeg"] = ".jpg",
            ["image/png"]  = ".png",
            ["image/gif"]  = ".gif",
            ["image/webp"] = ".webp"
        };

    private readonly BlobContainerClient _containerClient = blobServiceClient.GetBlobContainerClient(ContainerName);

    public async Task<ImageInfo> UploadImageAsync(Guid tenantId, Stream imageStream, string originalFileName, string contentType, CancellationToken ct = default)
    {
        var extension = MimeToExtension.GetValueOrDefault(contentType, ".bin");
        var imageId = Guid.NewGuid();
        var blobPath = $"{tenantId}/images/{imageId}{extension}";

        await _containerClient.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: ct);

        var blobClient = _containerClient.GetBlobClient(blobPath);
        await blobClient.UploadAsync(imageStream, new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = contentType }
        }, ct);

        logger.LogInformation("Uploaded image to blob: {BlobPath}", blobPath);

        return new ImageInfo(
            Id: imageId,
            Url: $"/images/{tenantId}/{imageId}",
            FileName: $"{imageId}{extension}",
            SizeBytes: imageStream.Length,
            UploadedAt: DateTimeOffset.UtcNow);
    }

    public async Task<IReadOnlyList<ImageInfo>> ListImagesAsync(Guid tenantId, int page, int pageSize, CancellationToken ct = default)
    {
        var prefix = $"{tenantId}/images/";
        var results = new List<ImageInfo>();
        var skip = (page - 1) * pageSize;
        var skipped = 0;
        var count = 0;

        await foreach (var blobItem in _containerClient.GetBlobsAsync(traits: BlobTraits.None, states: BlobStates.None, prefix: prefix, cancellationToken: ct))
        {
            if (skipped < skip) { skipped++; continue; }
            if (count >= pageSize)
            {
                break;
            }

            var relativeName = blobItem.Name.Substring(prefix.Length);
            var blobName = Path.GetFileNameWithoutExtension(relativeName);
            var fileName = Path.GetFileName(relativeName);

            if (!Guid.TryParse(blobName, out var imageId))
            {
                continue;
            }

            var blobClient = _containerClient.GetBlobClient(blobItem.Name);
            results.Add(new ImageInfo(
                Id: imageId,
                Url: $"/images/{tenantId}/{imageId}",
                FileName: fileName,
                SizeBytes: blobItem.Properties.ContentLength ?? 0,
                UploadedAt: blobItem.Properties.CreatedOn ?? DateTimeOffset.UtcNow));
            count++;
        }

        return results;
    }

    public async Task<int> CountImagesAsync(Guid tenantId, CancellationToken ct = default)
    {
        var prefix = $"{tenantId}/images/";
        var count = 0;
        await foreach (var _ in _containerClient.GetBlobsAsync(traits: BlobTraits.None, states: BlobStates.None, prefix: prefix, cancellationToken: ct))
        {
            count++;
        }

        return count;
    }

    public async Task<ImageStreamResult?> GetImageStreamAsync(Guid tenantId, Guid imageId, CancellationToken ct = default)
    {
        var prefix = $"{tenantId}/images/{imageId}";
        await using var enumerator = _containerClient
            .GetBlobsAsync(traits: BlobTraits.None, states: BlobStates.None, prefix: prefix, cancellationToken: ct)
            .GetAsyncEnumerator(ct);

        if (!await enumerator.MoveNextAsync())
        {
            return null;
        }

        var blobItem = enumerator.Current;
        var blobClient = _containerClient.GetBlobClient(blobItem.Name);
        var download = await blobClient.DownloadStreamingAsync(cancellationToken: ct);
        var contentType = blobItem.Properties.ContentType ?? "application/octet-stream";
        var fileName = Path.GetFileName(blobItem.Name);
        return new ImageStreamResult(download.Value.Content, contentType, fileName);
    }

    public async Task DeleteImageAsync(Guid tenantId, Guid imageId, CancellationToken ct = default)
    {
        var prefix = $"{tenantId}/images/{imageId}";

        await foreach (var blobItem in _containerClient.GetBlobsAsync(traits: BlobTraits.None, states: BlobStates.None, prefix: prefix, cancellationToken: ct))
        {
            var blobClient = _containerClient.GetBlobClient(blobItem.Name);
            await blobClient.DeleteIfExistsAsync(cancellationToken: ct);
            logger.LogInformation("Deleted image blob: {BlobName}", blobItem.Name);
        }
    }
}
