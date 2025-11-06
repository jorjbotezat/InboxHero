using Azure.Storage.Blobs.Models;

namespace InboxHero.EmailTemplateService.Infrastructure.Storage;

public sealed class AzureBlobTemplateStorage(
    BlobServiceClient blobServiceClient,
    ILogger<AzureBlobTemplateStorage> logger) : ITemplateStorageService
{
    private const string ContainerName = "email-templates";
    private const string HtmlFileName = "template.html";
    private const string JsonFileName = "template.json";

    public async Task<string> SaveHtmlAsync(Guid tenantId, Guid templateId, string htmlContent, CancellationToken cancellationToken = default)
    {
        var blobPath = BuildBlobPath(tenantId, templateId, HtmlFileName);
        await UploadBlobAsync(blobPath, htmlContent, "text/html", cancellationToken);

        logger.LogInformation("Saved HTML to blob: {BlobPath}", blobPath);
        return blobPath;
    }

    public async Task<string> SaveBeeFreeJsonAsync(Guid tenantId, Guid templateId, string jsonContent, CancellationToken cancellationToken = default)
    {
        var blobPath = BuildBlobPath(tenantId, templateId, JsonFileName);
        await UploadBlobAsync(blobPath, jsonContent, "application/json", cancellationToken);

        logger.LogInformation("Saved BeeFree JSON to blob: {BlobPath}", blobPath);
        return blobPath;
    }

    public async Task<string> GetHtmlAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default)
    {
        var blobPath = BuildBlobPath(tenantId, templateId, HtmlFileName);
        return await DownloadBlobAsync(blobPath, cancellationToken);
    }

    public async Task<string?> GetBeeFreeJsonAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default)
    {
        var blobPath = BuildBlobPath(tenantId, templateId, JsonFileName);

        var containerClient = blobServiceClient.GetBlobContainerClient(ContainerName);
        var blobClient = containerClient.GetBlobClient(blobPath);

        if (!await blobClient.ExistsAsync(cancellationToken))
            return null;

        return await DownloadBlobAsync(blobPath, cancellationToken);
    }

    public async Task DeleteTemplateFilesAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default)
    {
        var containerClient = blobServiceClient.GetBlobContainerClient(ContainerName);
        var prefix = $"{tenantId}/{templateId}/";

        await foreach (var blob in containerClient.GetBlobsAsync(prefix: prefix, cancellationToken: cancellationToken))
        {
            await containerClient.DeleteBlobIfExistsAsync(blob.Name, cancellationToken: cancellationToken);
            logger.LogInformation("Deleted blob: {BlobName}", blob.Name);
        }
    }

    public async Task DeleteBeeFreeJsonAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default)
    {
        var blobPath = BuildBlobPath(tenantId, templateId, JsonFileName);
        var containerClient = blobServiceClient.GetBlobContainerClient(ContainerName);

        await containerClient.DeleteBlobIfExistsAsync(blobPath, cancellationToken: cancellationToken);
        logger.LogInformation("Deleted BeeFree JSON blob: {BlobPath}", blobPath);
    }

    private async Task UploadBlobAsync(string blobPath, string content, string contentType, CancellationToken cancellationToken)
    {
        var containerClient = blobServiceClient.GetBlobContainerClient(ContainerName);
        await containerClient.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);

        var blobClient = containerClient.GetBlobClient(blobPath);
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
        var containerClient = blobServiceClient.GetBlobContainerClient(ContainerName);
        var blobClient = containerClient.GetBlobClient(blobPath);

        var response = await blobClient.DownloadContentAsync(cancellationToken);
        return response.Value.Content.ToString();
    }

    private static string BuildBlobPath(Guid tenantId, Guid templateId, string fileName)
        => $"{tenantId}/{templateId}/{fileName}";
}
