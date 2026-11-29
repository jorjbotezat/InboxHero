using System.Globalization;
using System.Text;

namespace InboxHero.SegmentationService.Infrastructure.Exports;

/// <summary>
/// Background worker that streams matching segment contacts from Elasticsearch into Azure Blob Storage as UTF-8 CSV.
/// </summary>
public sealed class SegmentCsvExportWorker(
    Channel<SegmentExportWorkItem> workChannel,
    IServiceScopeFactory scopeFactory,
    IExportJobCoordinator coordinator,
    IExportBlobStorage blobStorage,
    ExportDownloadSigner signer,
    TimeProvider timeProvider,
    ILogger<SegmentCsvExportWorker> logger) : BackgroundService
{
    internal const string CsvContentType = "text/csv; charset=utf-8";
    internal const int BatchSize = 1000;

    private static readonly string[] CsvHeaders =
    [
        "Id",
        "Email",
        "FirstName",
        "LastName",
        "PhoneNumber",
        "Company",
        "JobTitle",
        "CreatedAt",
        "LastModifiedAt",
        "CustomFields"
    ];

    internal async Task ProcessWorkItemAsync(
        SegmentExportWorkItem item,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<SegmentationServiceDbContext>();
            var searchService = scope.ServiceProvider.GetRequiredService<ISegmentSearchService>();

            var segment = await LoadSegmentAsync(dbContext, item, cancellationToken);
            if (segment is null)
            {
                coordinator.MarkFailed(item.TenantId, item.JobId, $"Segment '{item.SegmentId}' was not found.");
                return;
            }

            await ExportSegmentAsync(segment, item, searchService, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            coordinator.MarkFailed(item.TenantId, item.JobId, "Export was cancelled.");
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Failed to export segment {SegmentId} for tenant {TenantId} (job {JobId}).",
                item.SegmentId,
                item.TenantId,
                item.JobId);

            coordinator.MarkFailed(item.TenantId, item.JobId, "Failed to export segment contacts.");
        }
    }

    internal static string BuildFileName(string? segmentName, Guid segmentId)
    {
        var slug = SanitizeSlug(segmentName);
        var shortId = segmentId.ToString("N")[..8];
        return string.IsNullOrEmpty(slug)
            ? $"segment-{shortId}.csv"
            : $"segment-{slug}-{shortId}.csv";
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var item in workChannel.Reader.ReadAllAsync(stoppingToken))
            {
                await ProcessWorkItemAsync(item, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful shutdown
        }
    }

    private static Task<Segment?> LoadSegmentAsync(
        SegmentationServiceDbContext dbContext,
        SegmentExportWorkItem item,
        CancellationToken cancellationToken)
    {
        IQueryable<Segment> query = dbContext.Segments.AsNoTracking();
        if (dbContext.Database.IsCosmos())
        {
            query = query.WithPartitionKey(item.TenantId);
        }

        return query.FirstOrDefaultAsync(
            s => s.Id == item.SegmentId && s.TenantId == item.TenantId,
            cancellationToken);
    }

    private async Task ExportSegmentAsync(
        Segment segment,
        SegmentExportWorkItem item,
        ISegmentSearchService searchService,
        CancellationToken cancellationToken)
    {
        var totalRows = await searchService.GetContactCountAsync(segment, cancellationToken);
        coordinator.UpdateProgress(item.TenantId, item.JobId, processedRows: 0, totalRows: totalRows);

        var fileName = BuildFileName(segment.Name, segment.Id);
        var (processedRows, fileSizeBytes) = await WriteCsvToBlobAsync(
            segment, item, fileName, totalRows, searchService, cancellationToken);

        var expiresAt = timeProvider.GetUtcNow().Add(ExportBlobStorage.DefaultRetention);
        var queryString = signer.BuildQueryString(item.TenantId, item.JobId, fileName);
        var downloadUrl = $"/api/segments/exports/{item.JobId}/download?tenantId={item.TenantId}&{queryString}";

        coordinator.MarkCompleted(
            item.TenantId,
            item.JobId,
            fileName,
            CsvContentType,
            fileSizeBytes,
            downloadUrl,
            expiresAt,
            processedRows);
    }

    private async Task<(long ProcessedRows, long FileSizeBytes)> WriteCsvToBlobAsync(
        Segment segment,
        SegmentExportWorkItem item,
        string fileName,
        long totalRows,
        ISegmentSearchService searchService,
        CancellationToken cancellationToken)
    {
        await using var blobStream = await blobStorage.OpenWriteAsync(
            item.TenantId,
            item.JobId,
            fileName,
            CsvContentType,
            ExportBlobStorage.DefaultRetention,
            cancellationToken);

        await using var countingStream = new CountingWriteStream(blobStream);
        long processedRows = 0;

        await using (var csvWriter = new CsvExportWriter(countingStream, leaveOpen: true))
        {
            await csvWriter.WriteHeaderAsync(CsvHeaders, cancellationToken);

            await foreach (var contact in searchService.StreamContactsAsync(segment, BatchSize, cancellationToken))
            {
                await csvWriter.WriteRowAsync(MapContactRow(contact), cancellationToken);
                processedRows++;

                if (processedRows % BatchSize == 0)
                {
                    await csvWriter.FlushAsync(cancellationToken);
                    coordinator.UpdateProgress(item.TenantId, item.JobId, processedRows, totalRows);
                }
            }
        }

        await countingStream.FlushAsync(cancellationToken);
        return (processedRows, countingStream.BytesWritten);
    }

    private static string?[] MapContactRow(ContactSearchDocument contact) =>
    [
        contact.Id.ToString(),
        contact.Email,
        contact.FirstName,
        contact.LastName,
        contact.PhoneNumber,
        contact.Company,
        contact.JobTitle,
        contact.CreatedAt.ToString("O", CultureInfo.InvariantCulture),
        contact.LastModifiedAt?.ToString("O", CultureInfo.InvariantCulture),
        FormatCustomFields(contact.CustomFields)
    ];

    private static string? FormatCustomFields(ContactCustomFieldsDocument? customFields)
    {
        if (customFields is null)
        {
            return null;
        }

        var entries = new List<string>();
        AppendEntries(entries, customFields.Strings, static v => v);
        AppendEntries(entries, customFields.Numbers, static v => v.ToString(CultureInfo.InvariantCulture));
        AppendEntries(entries, customFields.Dates, static v => v.ToString("O", CultureInfo.InvariantCulture));
        AppendEntries(entries, customFields.Booleans, static v => v ? "true" : "false");

        return entries.Count == 0 ? null : string.Join("; ", entries);
    }

    private static void AppendEntries<TValue>(
        List<string> target,
        Dictionary<string, TValue>? source,
        Func<TValue, string> formatter)
    {
        if (source is null || source.Count == 0)
        {
            return;
        }

        foreach (var (key, value) in source.OrderBy(kvp => kvp.Key, StringComparer.Ordinal))
        {
            target.Add($"{key}={formatter(value)}");
        }
    }

    private static string SanitizeSlug(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        var lastWasDash = false;

        foreach (var ch in value.Trim())
        {
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(char.ToLowerInvariant(ch));
                lastWasDash = false;
            }
            else if (!lastWasDash && sb.Length > 0)
            {
                sb.Append('-');
                lastWasDash = true;
            }

            if (sb.Length >= 48)
            {
                break;
            }
        }

        return sb.ToString().Trim('-');
    }
}
