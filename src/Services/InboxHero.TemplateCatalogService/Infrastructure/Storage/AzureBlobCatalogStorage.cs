using Microsoft.Extensions.Logging;

namespace InboxHero.TemplateCatalogService.Infrastructure.Storage;

public sealed class AzureBlobCatalogStorage(
    BlobServiceClient blobServiceClient,
    ILogger<AzureBlobCatalogStorage> logger) : ICatalogStorageService
{
    private const string ContainerName = "template-catalog";

    private readonly BlobContainerClient _containerClient = blobServiceClient.GetBlobContainerClient(ContainerName);

    public async Task<string> SaveHtmlAsync(Guid templateId, string htmlContent, CancellationToken cancellationToken = default)
    {
        var blobPath = CatalogTemplate.BuildHtmlBlobPath(templateId);
        await UploadBlobAsync(blobPath, htmlContent, "text/html", cancellationToken);
        logger.LogInformation("Saved catalog HTML to blob: {BlobPath}", blobPath);
        return blobPath;
    }

    public async Task<string> SaveDesignJsonAsync(Guid templateId, string jsonContent, CancellationToken cancellationToken = default)
    {
        var blobPath = CatalogTemplate.BuildDesignJsonBlobPath(templateId);
        await UploadBlobAsync(blobPath, jsonContent, "application/json", cancellationToken);
        logger.LogInformation("Saved catalog design JSON to blob: {BlobPath}", blobPath);
        return blobPath;
    }

    public async Task<string> GetHtmlAsync(Guid templateId, CancellationToken cancellationToken = default)
    {
        var blobPath = CatalogTemplate.BuildHtmlBlobPath(templateId);
        var blobClient = _containerClient.GetBlobClient(blobPath);

        if (!await blobClient.ExistsAsync(cancellationToken))
        {
            return string.Empty;
        }

        return await DownloadBlobAsync(blobPath, cancellationToken);
    }

    public async Task<string?> GetDesignJsonAsync(Guid templateId, CancellationToken cancellationToken = default)
    {
        var blobPath = CatalogTemplate.BuildDesignJsonBlobPath(templateId);
        var blobClient = _containerClient.GetBlobClient(blobPath);

        if (!await blobClient.ExistsAsync(cancellationToken))
        {
            return null;
        }

        return await DownloadBlobAsync(blobPath, cancellationToken);
    }

    public async Task DeleteTemplateFilesAsync(Guid templateId, CancellationToken cancellationToken = default)
    {
        var prefix = $"catalog/{templateId}/";

        await foreach (var blobName in _containerClient
            .GetBlobsAsync(traits: BlobTraits.None, states: BlobStates.None, prefix: prefix, cancellationToken: cancellationToken)
            .Select(blob => blob.Name))
        {
            await _containerClient.DeleteBlobIfExistsAsync(blobName, cancellationToken: cancellationToken);
            logger.LogInformation("Deleted catalog blob: {BlobName}", blobName);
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
}
