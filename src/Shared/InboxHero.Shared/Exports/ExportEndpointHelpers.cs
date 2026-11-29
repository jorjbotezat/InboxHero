using System.Runtime.CompilerServices;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace InboxHero.Shared.Exports;

/// <summary>
/// Shared SSE streaming and unified download helpers for asynchronous export endpoints.
/// </summary>
public static class ExportEndpointHelpers
{
    public const string ProgressEventType = "export-progress";
    public const string CsvContentType = "text/csv; charset=utf-8";
    public const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FallbackContentType = "application/octet-stream";

    private static readonly HashSet<string> AllowedAreas =
    [
        with(StringComparer.OrdinalIgnoreCase),
        "contacts",
        "segments",
        "analytics"
    ];

    public static async IAsyncEnumerable<ExportJobSnapshot> StreamSnapshotsAsync(
        IExportJobCoordinator coordinator,
        Guid tenantId,
        Guid jobId,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var updates = coordinator.SubscribeAsync(tenantId, jobId, cancellationToken);
        await using var enumerator = updates.GetAsyncEnumerator(cancellationToken);

        while (await TryMoveNextAsync(enumerator, cancellationToken))
        {
            yield return enumerator.Current;
        }
    }

    public static async Task<Results<FileStreamHttpResult, BadRequest, UnauthorizedHttpResult, NotFound>> HandleSignedDownloadAsync(
        string area,
        Guid jobId,
        Guid? tenantId,
        string? fileName,
        long? expires,
        string? sig,
        IExportBlobStorage blobStorage,
        ExportDownloadSigner signer,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(area) || !AllowedAreas.Contains(area.Trim()))
        {
            return TypedResults.NotFound();
        }

        if (!tenantId.HasValue || tenantId.Value == Guid.Empty || !expires.HasValue || string.IsNullOrWhiteSpace(sig))
        {
            return TypedResults.Unauthorized();
        }

        if (!IsSafeFileName(fileName))
        {
            return TypedResults.BadRequest();
        }

        var normalizedArea = area.Trim().ToLowerInvariant();
        var trimmedFileName = fileName!.Trim();

        if (!signer.Verify(normalizedArea, tenantId.Value, jobId, trimmedFileName, expires.Value, sig))
        {
            return TypedResults.Unauthorized();
        }

        var stream = await blobStorage.OpenReadAsync(normalizedArea, tenantId.Value, jobId, trimmedFileName, cancellationToken);
        if (stream is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.File(stream, ResolveContentType(trimmedFileName), trimmedFileName);
    }

    public static string ResolveContentType(string fileName)
    {
        if (fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            return CsvContentType;
        }

        if (fileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            return ExcelContentType;
        }

        return FallbackContentType;
    }

    private static bool IsSafeFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        var trimmed = fileName.Trim();
        return !trimmed.Contains('/')
            && !trimmed.Contains('\\')
            && !trimmed.Contains("..", StringComparison.Ordinal);
    }

    private static async Task<bool> TryMoveNextAsync(
        IAsyncEnumerator<ExportJobSnapshot> enumerator,
        CancellationToken cancellationToken)
    {
        try
        {
            return await enumerator.MoveNextAsync();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
