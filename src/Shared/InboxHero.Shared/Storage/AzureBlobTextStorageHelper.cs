using System.Text;

using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace InboxHero.Shared.Storage;

/// <summary>
/// Shared Azure Blob Storage helpers for UTF-8 text blobs and prefix-based cleanup.
/// </summary>
public static class AzureBlobTextStorageHelper
{
    public static async Task UploadTextAsync(
        BlobContainerClient containerClient,
        string blobPath,
        string content,
        string contentType,
        CancellationToken cancellationToken)
    {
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

    public static async Task<string?> DownloadTextOrNullAsync(
        BlobContainerClient containerClient,
        string blobPath,
        CancellationToken cancellationToken)
    {
        var blobClient = containerClient.GetBlobClient(blobPath);
        if (!await blobClient.ExistsAsync(cancellationToken))
        {
            return null;
        }

        var response = await blobClient.DownloadContentAsync(cancellationToken);
        return response.Value.Content.ToString();
    }

    public static async Task<List<string>> DeleteByPrefixAsync(
        BlobContainerClient containerClient,
        string prefix,
        CancellationToken cancellationToken)
    {
        var deleted = new List<string>();

        await foreach (var blobName in containerClient
            .GetBlobsAsync(
                traits: BlobTraits.None,
                states: BlobStates.None,
                prefix: prefix,
                cancellationToken: cancellationToken)
            .Select(blobItem => blobItem.Name))
        {
            await containerClient.DeleteBlobIfExistsAsync(blobName, cancellationToken: cancellationToken);
            deleted.Add(blobName);
        }

        return deleted;
    }
}
