using Azure.Storage.Blobs.Models;

namespace InboxHero.EmailTemplateService.Infrastructure.Storage;

public sealed class AzureBlobTemplateStorage : ITemplateStorageService
{
    private const string ContainerName = "email-templates";
    private const string HtmlFileName = "template.html";
    private const string JsonFileName = "template.json";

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

    private readonly BlobContainerClient _containerClient;
    private readonly ILogger<AzureBlobTemplateStorage> _logger;

    public AzureBlobTemplateStorage(
        BlobServiceClient blobServiceClient,
        ILogger<AzureBlobTemplateStorage> logger)
    {
        _containerClient = blobServiceClient.GetBlobContainerClient(ContainerName);
        _logger = logger;
    }

    public async Task<string> SaveHtmlAsync(Guid tenantId, Guid templateId, string htmlContent, CancellationToken cancellationToken = default)
    {
        var blobPath = BuildBlobPath(tenantId, templateId, HtmlFileName);
        await UploadBlobAsync(blobPath, htmlContent, "text/html", cancellationToken);

        _logger.LogInformation("Saved HTML to blob: {BlobPath}", blobPath);
        return blobPath;
    }

    public async Task<string> SaveDesignJsonAsync(Guid tenantId, Guid templateId, string jsonContent, CancellationToken cancellationToken = default)
    {
        var blobPath = BuildBlobPath(tenantId, templateId, JsonFileName);
        await UploadBlobAsync(blobPath, jsonContent, "application/json", cancellationToken);

        _logger.LogInformation("Saved design JSON to blob: {BlobPath}", blobPath);
        return blobPath;
    }

    public async Task<string> GetHtmlAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default)
    {
        var blobPath = BuildBlobPath(tenantId, templateId, HtmlFileName);
        return await DownloadBlobAsync(blobPath, cancellationToken);
    }

    public async Task<string?> GetDesignJsonAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default)
    {
        var blobPath = BuildBlobPath(tenantId, templateId, JsonFileName);
        var blobClient = _containerClient.GetBlobClient(blobPath);

        if (!await blobClient.ExistsAsync(cancellationToken))
            return null;

        return await DownloadBlobAsync(blobPath, cancellationToken);
    }

    public async Task DeleteTemplateFilesAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default)
    {
        var prefix = $"{tenantId}/{templateId}/";

        await foreach (var blob in _containerClient.GetBlobsAsync(prefix: prefix, cancellationToken: cancellationToken))
        {
            await _containerClient.DeleteBlobIfExistsAsync(blob.Name, cancellationToken: cancellationToken);
            _logger.LogInformation("Deleted blob: {BlobName}", blob.Name);
        }
    }

    public async Task DeleteDesignJsonAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default)
    {
        var blobPath = BuildBlobPath(tenantId, templateId, JsonFileName);

        await _containerClient.DeleteBlobIfExistsAsync(blobPath, cancellationToken: cancellationToken);
        _logger.LogInformation("Deleted design JSON blob: {BlobPath}", blobPath);
    }

    public async Task<string> UploadImageAsync(Guid tenantId, Stream imageStream, string originalFileName, string contentType, CancellationToken ct = default)
    {
        // Derive the extension from the server-validated MIME type, not from the
        // client-supplied filename. This prevents storing blobs with dangerous extensions
        // such as .aspx, .php, or .exe that could be misinterpreted by CDNs or proxies.
        var extension = MimeToExtension.GetValueOrDefault(contentType, ".bin");
        var imageId = Guid.NewGuid();
        var blobPath = $"{tenantId}/images/{imageId}{extension}";

        await _containerClient.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: ct);

        var blobClient = _containerClient.GetBlobClient(blobPath);
        await blobClient.UploadAsync(imageStream, new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = contentType }
        }, ct);

        _logger.LogInformation("Uploaded image to blob: {BlobPath}", blobPath);
        return blobClient.Uri.ToString();
    }

    public async Task<IReadOnlyList<TenantImageInfo>> ListImagesAsync(Guid tenantId, int page, int pageSize, CancellationToken ct = default)
    {
        var prefix = $"{tenantId}/images/";
        var results = new List<TenantImageInfo>();
        var skip = (page - 1) * pageSize;
        var skipped = 0;
        var count = 0;

        await foreach (var blobItem in _containerClient.GetBlobsAsync(prefix: prefix, cancellationToken: ct))
        {
            if (skipped < skip) { skipped++; continue; }
            if (count >= pageSize) break;

            var relativeName = blobItem.Name.Substring(prefix.Length);
            var blobName = Path.GetFileNameWithoutExtension(relativeName);
            var fileName = Path.GetFileName(relativeName);

            if (!Guid.TryParse(blobName, out var imageId)) continue;

            var blobClient = _containerClient.GetBlobClient(blobItem.Name);
            results.Add(new TenantImageInfo(
                Id: imageId,
                Url: blobClient.Uri.ToString(),
                FileName: fileName,
                SizeBytes: blobItem.Properties.ContentLength ?? 0,
                UploadedAt: blobItem.Properties.CreatedOn ?? DateTimeOffset.UtcNow));
            count++;
        }

        return results;
    }

    public async Task DeleteImageAsync(Guid tenantId, Guid imageId, CancellationToken ct = default)
    {
        var prefix = $"{tenantId}/images/{imageId}";

        await foreach (var blobItem in _containerClient.GetBlobsAsync(prefix: prefix, cancellationToken: ct))
        {
            var blobClient = _containerClient.GetBlobClient(blobItem.Name);
            await blobClient.DeleteIfExistsAsync(cancellationToken: ct);
            _logger.LogInformation("Deleted image blob: {BlobName}", blobItem.Name);
        }
    }

    private async Task UploadBlobAsync(string blobPath, string content, string contentType, CancellationToken cancellationToken)
    {
        await _containerClient.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);

        var blobClient = _containerClient.GetBlobClient(blobPath);
        var bytes = Encoding.UTF8.GetBytes(content);

        using var stream = new MemoryStream(bytes);
        await blobClient.UploadAsync(
            stream,
            new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders { ContentType = contentType }
            },
            cancellationToken: cancellationToken);
    }

    private async Task<string> DownloadBlobAsync(string blobPath, CancellationToken cancellationToken)
    {
        var blobClient = _containerClient.GetBlobClient(blobPath);

        var response = await blobClient.DownloadContentAsync(cancellationToken);
        return response.Value.Content.ToString();
    }

    private static string BuildBlobPath(Guid tenantId, Guid templateId, string fileName)
        => $"{tenantId}/{templateId}/{fileName}";
}
