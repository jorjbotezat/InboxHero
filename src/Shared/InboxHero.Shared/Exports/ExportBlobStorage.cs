using System.Globalization;

using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace InboxHero.Shared.Exports;

/// <summary>
/// Azure Blob Storage implementation for export files stored under <c>exports/{tenantId:N}/{area}/{jobId:N}/{fileName}</c>.
/// </summary>
public sealed class ExportBlobStorage : IExportBlobStorage
{
    public const string DefaultContainerName = "exports";
    public const string ExpiresAtMetadataKey = "ExpiresAtUtc";
    public const string AllAreas = "*";
    public static readonly TimeSpan DefaultRetention = TimeSpan.FromHours(24);

    private readonly BlobContainerClient _containerClient;
    private readonly string _area;
    private readonly TimeProvider _timeProvider;

    public ExportBlobStorage(
        BlobServiceClient blobServiceClient,
        string area,
        TimeProvider? timeProvider = null)
        : this(
            (blobServiceClient ?? throw new ArgumentNullException(nameof(blobServiceClient)))
                .GetBlobContainerClient(DefaultContainerName),
            area,
            timeProvider)
    {
    }

    public ExportBlobStorage(
        BlobContainerClient containerClient,
        string area,
        TimeProvider? timeProvider = null)
    {
        _containerClient = containerClient ?? throw new ArgumentNullException(nameof(containerClient));
        if (string.IsNullOrWhiteSpace(area))
        {
            throw new ArgumentException("Export area cannot be empty.", nameof(area));
        }

        _area = area.Trim().Trim('/');
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public string BuildBlobPath(Guid tenantId, Guid jobId, string fileName) =>
        BuildBlobPath(_area, tenantId, jobId, fileName);

    public async Task<Stream> OpenWriteAsync(
        Guid tenantId,
        Guid jobId,
        string fileName,
        string contentType,
        TimeSpan? retention = null,
        CancellationToken cancellationToken = default)
    {
        await _containerClient.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);

        var blobClient = _containerClient.GetBlobClient(BuildBlobPath(tenantId, jobId, fileName));
        var options = new BlobOpenWriteOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = contentType },
            Metadata = BuildMetadata(retention)
        };

        return await blobClient.OpenWriteAsync(overwrite: true, options, cancellationToken);
    }

    public async Task UploadFileAsync(
        Guid tenantId,
        Guid jobId,
        string fileName,
        string contentType,
        Stream content,
        TimeSpan? retention = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        await _containerClient.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);

        var blobClient = _containerClient.GetBlobClient(BuildBlobPath(tenantId, jobId, fileName));
        var options = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = contentType },
            Metadata = BuildMetadata(retention)
        };

        await blobClient.UploadAsync(content, options, cancellationToken);
    }

    public Task<Stream?> OpenReadAsync(
        Guid tenantId,
        Guid jobId,
        string fileName,
        CancellationToken cancellationToken = default) =>
        OpenReadAsync(_area, tenantId, jobId, fileName, cancellationToken);

    public async Task<Stream?> OpenReadAsync(
        string area,
        Guid tenantId,
        Guid jobId,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        var blobClient = _containerClient.GetBlobClient(BuildBlobPath(area, tenantId, jobId, fileName));
        if (!await blobClient.ExistsAsync(cancellationToken))
        {
            return null;
        }

        return await blobClient.OpenReadAsync(cancellationToken: cancellationToken);
    }

    public async Task<int> DeleteExpiredBlobsAsync(CancellationToken cancellationToken = default)
    {
        if (!await _containerClient.ExistsAsync(cancellationToken))
        {
            return 0;
        }

        var now = _timeProvider.GetUtcNow();
        var deletedCount = 0;

        await foreach (var blob in _containerClient.GetBlobsAsync(
            traits: BlobTraits.Metadata,
            states: BlobStates.None,
            prefix: null,
            cancellationToken: cancellationToken))
        {
            if (!BelongsToArea(blob.Name) || !IsExpired(blob.Metadata, now))
            {
                continue;
            }

            await _containerClient.DeleteBlobIfExistsAsync(blob.Name, cancellationToken: cancellationToken);
            deletedCount++;
        }

        return deletedCount;
    }

    private static string BuildBlobPath(string area, Guid tenantId, Guid jobId, string fileName)
    {
        var sanitizedArea = ValidateArea(area);

        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        }

        if (jobId == Guid.Empty)
        {
            throw new ArgumentException("JobId cannot be empty.", nameof(jobId));
        }

        var sanitizedFileName = ValidateFileName(fileName);
        return $"{tenantId:N}/{sanitizedArea}/{jobId:N}/{sanitizedFileName}";
    }

    private Dictionary<string, string> BuildMetadata(TimeSpan? retention)
    {
        var effectiveRetention = retention ?? DefaultRetention;
        if (effectiveRetention <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(retention), "Retention must be greater than zero.");
        }

        var expiresAt = _timeProvider.GetUtcNow().Add(effectiveRetention);
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [ExpiresAtMetadataKey] = expiresAt.ToString("O", CultureInfo.InvariantCulture)
        };
    }

    private bool BelongsToArea(string blobName)
    {
        var segments = blobName.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 4)
        {
            return false;
        }

        return string.Equals(_area, AllAreas, StringComparison.Ordinal)
            || string.Equals(segments[1], _area, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsExpired(IDictionary<string, string>? metadata, DateTimeOffset now)
    {
        if (metadata is null || !metadata.TryGetValue(ExpiresAtMetadataKey, out var rawExpiry))
        {
            return false;
        }

        return DateTimeOffset.TryParse(
            rawExpiry,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var expiresAt) && expiresAt <= now;
    }

    private static string ValidateArea(string area)
    {
        if (string.IsNullOrWhiteSpace(area))
        {
            throw new ArgumentException("Export area cannot be empty.", nameof(area));
        }

        var trimmed = area.Trim().Trim('/').ToLowerInvariant();
        if (trimmed.Length == 0 || trimmed == AllAreas || trimmed.Contains('/') || trimmed.Contains('\\') || trimmed.Contains("..", StringComparison.Ordinal))
        {
            throw new ArgumentException("Export area must be a single valid path segment.", nameof(area));
        }

        return trimmed;
    }

    private static string ValidateFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new ArgumentException("FileName cannot be empty.", nameof(fileName));
        }

        var trimmed = fileName.Trim();
        if (trimmed.Contains('/') || trimmed.Contains('\\') || trimmed.Contains("..", StringComparison.Ordinal))
        {
            throw new ArgumentException("FileName must not contain path separators or traversal segments.", nameof(fileName));
        }

        return trimmed;
    }
}
