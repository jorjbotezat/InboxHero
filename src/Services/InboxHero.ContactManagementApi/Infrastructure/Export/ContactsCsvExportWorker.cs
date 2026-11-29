using System.Globalization;
using System.Threading.Channels;

using InboxHero.Shared.Exports;

namespace InboxHero.ContactManagementApi.Infrastructure.Export;

/// <summary>
/// Background worker that streams tenant contacts from Elasticsearch into a CSV blob in Azure Storage.
/// </summary>
public sealed class ContactsCsvExportWorker(
    ChannelReader<ContactsExportWorkItem> channelReader,
    IServiceScopeFactory scopeFactory,
    IContactsExportReader contactsReader,
    IExportBlobStorage blobStorage,
    IExportJobCoordinator coordinator,
    ExportDownloadSigner downloadSigner,
    ILogger<ContactsCsvExportWorker> logger,
    TimeProvider? timeProvider = null) : BackgroundService
{
    public const string CsvContentType = "text/csv; charset=utf-8";
    public const int BatchSize = 1000;

    private static readonly string[] StandardColumns =
    [
        "Email",
        "FirstName",
        "LastName",
        "PhoneNumber",
        "Company",
        "JobTitle",
        "CreatedAt",
        "LastModifiedAt"
    ];

    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task ProcessJobAsync(ContactsExportWorkItem workItem, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(workItem);

        try
        {
            var customFields = await LoadSortedCustomFieldsAsync(workItem.TenantId, cancellationToken);
            var totalRows = await contactsReader.CountContactsAsync(workItem.TenantId, cancellationToken);
            coordinator.UpdateProgress(workItem.TenantId, workItem.JobId, 0, totalRows);

            var now = _timeProvider.GetUtcNow();
            var fileName = $"contacts-export-{now:yyyyMMdd-HHmmss}.csv";
            var (processedRows, fileSizeBytes) = await WriteExportCsvAsync(
                workItem,
                fileName,
                customFields,
                totalRows,
                cancellationToken);

            var signedQuery = downloadSigner.BuildQueryString(workItem.TenantId, workItem.JobId, fileName);
            var downloadUrl = $"/api/contacts/exports/{workItem.JobId}/download?tenantId={workItem.TenantId}&{signedQuery}";
            var expiresAt = _timeProvider.GetUtcNow().Add(ExportBlobStorage.DefaultRetention);

            coordinator.MarkCompleted(
                workItem.TenantId,
                workItem.JobId,
                fileName,
                CsvContentType,
                fileSizeBytes,
                downloadUrl,
                expiresAt,
                processedRows);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(
                ex,
                "Contacts CSV export job {JobId} failed for tenant {TenantId}.",
                workItem.JobId,
                workItem.TenantId);
            coordinator.MarkFailed(workItem.TenantId, workItem.JobId, ex.Message);
        }
        catch (OperationCanceledException)
        {
            coordinator.MarkFailed(workItem.TenantId, workItem.JobId, "Export job was cancelled.");
            throw;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var workItem in channelReader.ReadAllAsync(stoppingToken))
        {
            await ProcessJobAsync(workItem, stoppingToken);
        }
    }

    private async Task<IReadOnlyList<CustomFieldDefinition>> LoadSortedCustomFieldsAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ContactManagementDbContext>();

        var query = dbContext.ContactSchemas.AsNoTracking();
        if (dbContext.Database.IsCosmos())
        {
            query = query.WithPartitionKey(tenantId);
        }

        var schema = await query.FirstOrDefaultAsync(s => s.TenantId == tenantId, cancellationToken);
        if (schema is null || schema.Fields.Count == 0)
        {
            return [];
        }

        return [.. schema.Fields.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)];
    }

    private async Task<(long ProcessedRows, long FileSizeBytes)> WriteExportCsvAsync(
        ContactsExportWorkItem workItem,
        string fileName,
        IReadOnlyList<CustomFieldDefinition> customFields,
        long? totalRows,
        CancellationToken cancellationToken)
    {
        await using var blobStream = await blobStorage.OpenWriteAsync(
            workItem.TenantId,
            workItem.JobId,
            fileName,
            CsvContentType,
            ExportBlobStorage.DefaultRetention,
            cancellationToken);

        await using var countingStream = new CountingWriteStream(blobStream, leaveOpen: true);
        long processedRows = 0;

        await using (var csvWriter = new CsvExportWriter(countingStream, leaveOpen: true))
        {
            var headers = BuildHeaders(customFields);
            await csvWriter.WriteHeaderAsync(headers, cancellationToken);

            await foreach (var batch in contactsReader.StreamContactBatchesAsync(
                workItem.TenantId,
                BatchSize,
                cancellationToken))
            {
                foreach (var contact in batch)
                {
                    var row = BuildRow(contact, customFields);
                    await csvWriter.WriteRowAsync(row, cancellationToken);
                    processedRows++;
                }

                await csvWriter.FlushAsync(cancellationToken);
                coordinator.UpdateProgress(workItem.TenantId, workItem.JobId, processedRows, totalRows);
            }
        }

        return (processedRows, countingStream.BytesWritten);
    }

    private static string[] BuildHeaders(IReadOnlyList<CustomFieldDefinition> customFields)
    {
        if (customFields.Count == 0)
        {
            return StandardColumns;
        }

        var headers = new string[StandardColumns.Length + customFields.Count];
        StandardColumns.CopyTo(headers, 0);
        for (var i = 0; i < customFields.Count; i++)
        {
            headers[StandardColumns.Length + i] = customFields[i].Name;
        }

        return headers;
    }

    private static string?[] BuildRow(
        ContactSearchDocument contact,
        IReadOnlyList<CustomFieldDefinition> customFields)
    {
        var row = new string?[StandardColumns.Length + customFields.Count];
        row[0] = contact.Email;
        row[1] = contact.FirstName;
        row[2] = contact.LastName;
        row[3] = contact.PhoneNumber;
        row[4] = contact.Company;
        row[5] = contact.JobTitle;
        row[6] = contact.CreatedAt.ToString("O", CultureInfo.InvariantCulture);
        row[7] = contact.LastModifiedAt?.ToString("O", CultureInfo.InvariantCulture);

        for (var i = 0; i < customFields.Count; i++)
        {
            row[StandardColumns.Length + i] = FormatCustomFieldValue(contact.CustomFields, customFields[i]);
        }

        return row;
    }

    private static string? FormatCustomFieldValue(
        ContactCustomFieldsDocument? customFields,
        CustomFieldDefinition field)
    {
        if (customFields is null)
        {
            return null;
        }

        return field.Type switch
        {
            ContactFieldType.String =>
                customFields.Strings.TryGetValue(field.Name, out var strVal) ? strVal : null,
            ContactFieldType.Number =>
                customFields.Numbers.TryGetValue(field.Name, out var numVal)
                    ? numVal.ToString("G17", CultureInfo.InvariantCulture)
                    : null,
            ContactFieldType.Date =>
                customFields.Dates.TryGetValue(field.Name, out var dateVal)
                    ? dateVal.ToString("O", CultureInfo.InvariantCulture)
                    : null,
            ContactFieldType.Boolean =>
                customFields.Booleans.TryGetValue(field.Name, out var boolVal)
                    ? FormatBoolean(boolVal)
                    : null,
            _ => null
        };
    }

    private static string FormatBoolean(bool value) => value ? "true" : "false";
}
