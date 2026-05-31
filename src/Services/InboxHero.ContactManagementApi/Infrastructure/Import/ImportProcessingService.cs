using System.Threading.Channels;
using CsvHelper;
using CsvHelper.Configuration;
using InboxHero.ContactManagement.Domain.ContactSchemaAggregate;

namespace InboxHero.ContactManagementApi.Infrastructure.Import;

/// <summary>Identifies an import job to be processed, including the partition key (TenantId).</summary>
public sealed record ImportJobQueueItem(Guid JobId, Guid TenantId);

public interface IImportJobQueue
{
    void Enqueue(Guid jobId, Guid tenantId);
}

public sealed class ImportProcessingService(
    Channel<ImportJobQueueItem> channel,
    IServiceScopeFactory scopeFactory,
    ILogger<ImportProcessingService> logger)
    : BackgroundService, IImportJobQueue
{
    public void Enqueue(Guid jobId, Guid tenantId) =>
        channel.Writer.TryWrite(new ImportJobQueueItem(jobId, tenantId));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var item in channel.Reader.ReadAllAsync(stoppingToken))
        {
            await ProcessJobAsync(item.JobId, item.TenantId, stoppingToken);
        }
    }

    private async Task ProcessJobAsync(Guid jobId, Guid tenantId, CancellationToken stoppingToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContactManagementDbContext>();
        var blobStorage = scope.ServiceProvider.GetRequiredService<IImportBlobStorage>();

        // Use partition key (TenantId) in the query to avoid a cross-partition fan-out
        var job = await db.ImportJobs
            .FirstOrDefaultAsync(j => j.Id == jobId && j.TenantId == tenantId, stoppingToken);

        if (job is null)
        {
            logger.LogWarning("Import job {JobId} not found", jobId);
            return;
        }

        try
        {
            var schema = await db.ContactSchemas
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.TenantId == job.TenantId, stoppingToken);

            var csvStream = await blobStorage.DownloadFileAsync(job.BlobPath, stoppingToken);

            using var reader = new StreamReader(csvStream);
            var config = new CsvConfiguration(CultureInfo.InvariantCulture) { HasHeaderRecord = true };
            using var csv = new CsvReader(reader, config);

            var errorRows = new List<(Dictionary<string, string> Row, string Error)>();
            int totalRows = 0;
            int processedRows = 0;
            int skippedRows = 0;

            csv.Read();
            csv.ReadHeader();

            while (csv.Read())
            {
                totalRows++;
                var rowData = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var mapping in job.ColumnMappings)
                {
                    var csvColumn = mapping.Key;
                    var contactProperty = mapping.Value;
                    var value = csv.GetField(csvColumn) ?? string.Empty;
                    rowData[contactProperty] = value;
                }

                var (success, errorMessage) = await ProcessRowAsync(db, schema, job, rowData, stoppingToken);
                if (success)
                {
                    processedRows++;
                }
                else if (errorMessage == "__skip__")
                {
                    skippedRows++;
                }
                else
                {
                    errorRows.Add((rowData, errorMessage ?? "Unknown error"));
                }

                if (totalRows % 50 == 0)
                {
                    job.UpdateProgress(totalRows, processedRows, skippedRows, errorRows.Count);
                    await db.SaveChangesAsync(stoppingToken);
                }
            }

            job.UpdateProgress(totalRows, processedRows, skippedRows, errorRows.Count);

            string? errorBlobPath = null;
            if (errorRows.Count > 0)
            {
                errorBlobPath = await WriteErrorReportAsync(blobStorage, job, errorRows, stoppingToken);
            }

            job.Complete(errorBlobPath);
            await db.SaveChangesAsync(stoppingToken);

            logger.LogInformation(
                "Import job {JobId} completed. Total={Total} Processed={Processed} Skipped={Skipped} Errors={Errors}",
                jobId, totalRows, processedRows, skippedRows, errorRows.Count);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Import job {JobId} failed", jobId);
            job.Fail();
            await db.SaveChangesAsync(stoppingToken);
        }
    }

    private static async Task<(bool Success, string? ErrorMessage)> ProcessRowAsync(
        ContactManagementDbContext db,
        ContactSchema? schema,
        ImportJob job,
        Dictionary<string, string> rowData,
        CancellationToken ct)
    {
        if (!rowData.TryGetValue("Email", out var email) || string.IsNullOrWhiteSpace(email))
        {
            return (false, "Email is required");
        }

        var customFields = rowData
            .Where(kv => !string.Equals(kv.Key, "Email", StringComparison.OrdinalIgnoreCase)
                      && !string.Equals(kv.Key, "FirstName", StringComparison.OrdinalIgnoreCase)
                      && !string.Equals(kv.Key, "LastName", StringComparison.OrdinalIgnoreCase)
                      && !string.Equals(kv.Key, "PhoneNumber", StringComparison.OrdinalIgnoreCase)
                      && !string.Equals(kv.Key, "Company", StringComparison.OrdinalIgnoreCase)
                      && !string.Equals(kv.Key, "JobTitle", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(kv => kv.Key, kv => (string?)kv.Value);

        if (schema is not null)
        {
            foreach (var field in schema.FieldDefinitions.Where(f => f.IsRequired))
            {
                if (!customFields.TryGetValue(field.Name, out var v) || string.IsNullOrWhiteSpace(v))
                {
                    return (false, field.ErrorMessage ?? $"Field '{field.Name}' is required.");
                }
            }

            foreach (var (key, value) in customFields)
            {
                var fieldDef = schema.FieldDefinitions
                    .FirstOrDefault(f => f.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
                if (fieldDef != default && !fieldDef.Validate(value, out var fieldError))
                {
                    return (false, fieldError!);
                }
            }
        }

        EmailAddress emailAddress;
        try
        {
            emailAddress = new EmailAddress(email);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }

        var existing = await db.Contacts
            .Where(c => c.TenantId == job.TenantId && c.Email == emailAddress)
            .FirstOrDefaultAsync(ct);

        rowData.TryGetValue("FirstName", out var firstName);
        rowData.TryGetValue("LastName", out var lastName);
        rowData.TryGetValue("PhoneNumber", out var phoneNumber);
        rowData.TryGetValue("Company", out var company);
        rowData.TryGetValue("JobTitle", out var jobTitle);

        if (existing is null)
        {
            var contact = new Contact(
                tenantId: job.TenantId,
                email: emailAddress,
                firstName: string.IsNullOrWhiteSpace(firstName) ? null : firstName,
                lastName: string.IsNullOrWhiteSpace(lastName) ? null : lastName,
                phoneNumber: string.IsNullOrWhiteSpace(phoneNumber) ? null : phoneNumber,
                company: string.IsNullOrWhiteSpace(company) ? null : company,
                jobTitle: string.IsNullOrWhiteSpace(jobTitle) ? null : jobTitle,
                customFields: customFields.Count > 0 ? customFields.ToDictionary(kv => kv.Key, kv => kv.Value) : null
            );
            await db.Contacts.AddAsync(contact, ct);
            await db.SaveChangesAsync(ct);
            return (true, null);
        }

        if (job.DuplicateStrategy == DuplicateStrategy.Skip)
        {
            return (false, "__skip__");
        }

        existing.Update(
            firstName: string.IsNullOrWhiteSpace(firstName) ? null : firstName,
            lastName: string.IsNullOrWhiteSpace(lastName) ? null : lastName,
            phoneNumber: string.IsNullOrWhiteSpace(phoneNumber) ? null : phoneNumber,
            company: string.IsNullOrWhiteSpace(company) ? null : company,
            jobTitle: string.IsNullOrWhiteSpace(jobTitle) ? null : jobTitle,
            customFields: customFields.Count > 0 ? customFields.ToDictionary(kv => kv.Key, kv => kv.Value) : null
        );
        await db.SaveChangesAsync(ct);
        return (true, null);
    }

    private static async Task<string> WriteErrorReportAsync(
        IImportBlobStorage blobStorage,
        ImportJob job,
        List<(Dictionary<string, string> Row, string Error)> errorRows,
        CancellationToken ct)
    {
        using var ms = new MemoryStream();
        using var writer = new StreamWriter(ms, leaveOpen: true);
        var config = new CsvConfiguration(CultureInfo.InvariantCulture);
        using var csvWriter = new CsvWriter(writer, config);

        var allKeys = errorRows.SelectMany(r => r.Row.Keys).Distinct().ToList();
        allKeys.Add("_Error");

        foreach (var key in allKeys)
        {
            csvWriter.WriteField(key);
        }

        await csvWriter.NextRecordAsync();

        foreach (var (row, error) in errorRows)
        {
            foreach (var key in allKeys)
            {
                if (string.Equals(key, "_Error", StringComparison.Ordinal))
                {
                    csvWriter.WriteField(error);
                }
                else
                {
                    csvWriter.WriteField(row.TryGetValue(key, out var v) ? v : string.Empty);
                }
            }

            await csvWriter.NextRecordAsync();
        }

        await writer.FlushAsync(ct);
        return await blobStorage.UploadErrorReportAsync(job.TenantId, job.Id, ms.ToArray(), ct);
    }
}
