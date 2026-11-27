using InboxHero.Shared.Storage;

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
        await AzureBlobTextStorageHelper.UploadTextAsync(_containerClient, blobPath, htmlContent, "text/html", cancellationToken);
        logger.LogInformation("Saved catalog HTML to blob: {BlobPath}", blobPath);
        return blobPath;
    }

    public async Task<string> SaveDesignJsonAsync(Guid templateId, string jsonContent, CancellationToken cancellationToken = default)
    {
        var blobPath = CatalogTemplate.BuildDesignJsonBlobPath(templateId);
        await AzureBlobTextStorageHelper.UploadTextAsync(_containerClient, blobPath, jsonContent, "application/json", cancellationToken);
        logger.LogInformation("Saved catalog design JSON to blob: {BlobPath}", blobPath);
        return blobPath;
    }

    public async Task<string> GetHtmlAsync(Guid templateId, CancellationToken cancellationToken = default)
    {
        var blobPath = CatalogTemplate.BuildHtmlBlobPath(templateId);
        return await AzureBlobTextStorageHelper.DownloadTextOrNullAsync(_containerClient, blobPath, cancellationToken)
            ?? string.Empty;
    }

    public Task<string?> GetDesignJsonAsync(Guid templateId, CancellationToken cancellationToken = default)
    {
        var blobPath = CatalogTemplate.BuildDesignJsonBlobPath(templateId);
        return AzureBlobTextStorageHelper.DownloadTextOrNullAsync(_containerClient, blobPath, cancellationToken);
    }

    public async Task DeleteTemplateFilesAsync(Guid templateId, CancellationToken cancellationToken = default)
    {
        var deleted = await AzureBlobTextStorageHelper.DeleteByPrefixAsync(
            _containerClient, $"catalog/{templateId}/", cancellationToken);

        foreach (var blobName in deleted)
        {
            logger.LogInformation("Deleted catalog blob: {BlobName}", blobName);
        }
    }
}
