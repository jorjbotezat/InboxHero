using Azure.Storage.Blobs.Models;

namespace InboxHero.EmailTemplateService.Infrastructure.Storage;

public sealed class AzureBlobTemplateStorage(
    BlobServiceClient blobServiceClient,
    ILogger<AzureBlobTemplateStorage> logger) : ITemplateStorageService
{
    private const string ContainerName = "email-templates";
    private const string HtmlFileName = "template.html";
    private const string JsonFileName = "template.json";
    private const string ThumbnailFileName = "thumbnail.png";

    private readonly BlobContainerClient _containerClient = blobServiceClient.GetBlobContainerClient(ContainerName);

    public async Task<string> SaveHtmlAsync(Guid tenantId, Guid templateId, string htmlContent, CancellationToken cancellationToken = default)
    {
        var blobPath = BuildBlobPath(tenantId, templateId, HtmlFileName);
        await UploadBlobAsync(blobPath, htmlContent, "text/html", cancellationToken);

        logger.LogInformation("Saved HTML to blob: {BlobPath}", blobPath);
        return blobPath;
    }

    public async Task<string> SaveDesignJsonAsync(Guid tenantId, Guid templateId, string jsonContent, CancellationToken cancellationToken = default)
    {
        var blobPath = BuildBlobPath(tenantId, templateId, JsonFileName);
        await UploadBlobAsync(blobPath, jsonContent, "application/json", cancellationToken);

        logger.LogInformation("Saved design JSON to blob: {BlobPath}", blobPath);
        return blobPath;
    }

    public async Task<string> GetHtmlAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default)
    {
        var blobPath = BuildBlobPath(tenantId, templateId, HtmlFileName);
        var blobClient = _containerClient.GetBlobClient(blobPath);

        if (!await blobClient.ExistsAsync(cancellationToken))
        {
            return string.Empty;
        }

        return await DownloadBlobAsync(blobPath, cancellationToken);
    }

    public async Task<string?> GetDesignJsonAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default)
    {
        var blobPath = BuildBlobPath(tenantId, templateId, JsonFileName);
        var blobClient = _containerClient.GetBlobClient(blobPath);

        if (!await blobClient.ExistsAsync(cancellationToken))
        {
            return null;
        }

        return await DownloadBlobAsync(blobPath, cancellationToken);
    }

    public async Task<string> SaveThumbnailAsync(Guid tenantId, Guid templateId, byte[] imageBytes, CancellationToken cancellationToken = default)
    {
        var blobPath = BuildBlobPath(tenantId, templateId, ThumbnailFileName);
        await _containerClient.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);

        var blobClient = _containerClient.GetBlobClient(blobPath);
        using var stream = new MemoryStream(imageBytes);
        await blobClient.UploadAsync(
            stream,
            new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders
                {
                    ContentType = "image/png",
                    CacheControl = "public, max-age=86400"
                }
            },
            cancellationToken: cancellationToken);

        logger.LogInformation("Saved thumbnail to blob: {BlobPath}", blobPath);
        return blobPath;
    }

    public async Task<ImageStreamResult?> GetThumbnailStreamAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default)
    {
        var blobPath = BuildBlobPath(tenantId, templateId, ThumbnailFileName);
        var blobClient = _containerClient.GetBlobClient(blobPath);

        if (!await blobClient.ExistsAsync(cancellationToken))
        {
            return null;
        }

        var download = await blobClient.DownloadStreamingAsync(cancellationToken: cancellationToken);
        return new ImageStreamResult(download.Value.Content, "image/png", ThumbnailFileName);
    }

    public async Task DeleteTemplateFilesAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default)
    {
        var prefix = $"{tenantId}/{templateId}/";

        await foreach (var blobName in _containerClient
            .GetBlobsAsync(traits: BlobTraits.None, states: BlobStates.None, prefix: prefix, cancellationToken: cancellationToken)
            .Select(blob => blob.Name))
        {
            await _containerClient.DeleteBlobIfExistsAsync(blobName, cancellationToken: cancellationToken);
            logger.LogInformation("Deleted blob: {BlobName}", blobName);
        }
    }

    public async Task DeleteDesignJsonAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default)
    {
        var blobPath = BuildBlobPath(tenantId, templateId, JsonFileName);

        await _containerClient.DeleteBlobIfExistsAsync(blobPath, cancellationToken: cancellationToken);
        logger.LogInformation("Deleted design JSON blob: {BlobPath}", blobPath);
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
