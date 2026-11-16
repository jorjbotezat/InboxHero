using Azure;
using Azure.Data.Tables;
using InboxHero.ContactManagementApi.Features.Contacts.Import.GetConflicts;
using InboxHero.ContactManagementApi.Features.Contacts.Import.Stage;
using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public sealed class CsvImportRowProcessor(
    ContactManagementDbContext dbContext,
    TableServiceClient tableServiceClient,
    ILogger<CsvImportRowProcessor> logger) : ICsvImportRowProcessor
{
    private static readonly System.Text.Json.JsonSerializerOptions JsonOptions = new(System.Text.Json.JsonSerializerDefaults.Web);

    public async Task<StagedRowProcessOutcome> ProcessRowAsync(
        Guid tenantId,
        CsvImportStagingEntity row,
        DuplicateHandlingMode duplicateMode,
        ContactSchema? schema,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (!TryParseEmail(row.Email, out var email, out var error))
            {
                return await MarkRowFailedAsync(row, error!, cancellationToken);
            }

            var existing = await FindExistingContactAsync(tenantId, email!, cancellationToken);
            return existing is null
                ? await CreateNewContactAsync(tenantId, email!, row, schema, cancellationToken)
                : await HandleDuplicateContactAsync(existing, row, duplicateMode, schema, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed processing CSV import row {RowNumber} for job {JobId}.", row.RowNumber, row.JobId);
            return await MarkRowFailedAsync(row, ex.Message, cancellationToken);
        }
    }

    private static bool TryParseEmail(string? rawEmail, out EmailAddress? email, out string? error)
    {
        email = null;
        if (string.IsNullOrWhiteSpace(rawEmail))
        {
            error = "Email is required.";
            return false;
        }

        try
        {
            email = new EmailAddress(rawEmail.Trim());
            error = null;
            return true;
        }
        catch (ArgumentException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private async Task<Contact?> FindExistingContactAsync(
        Guid tenantId,
        EmailAddress email,
        CancellationToken cancellationToken)
    {
        var contactsQuery = dbContext.Contacts.AsQueryable();
        if (dbContext.Database.IsCosmos())
        {
            contactsQuery = contactsQuery.WithPartitionKey(tenantId);
        }

        return await contactsQuery.FirstOrDefaultAsync(
            c => c.TenantId == tenantId && c.Email == email,
            cancellationToken);
    }

    private async Task<StagedRowProcessOutcome> CreateNewContactAsync(
        Guid tenantId,
        EmailAddress email,
        CsvImportStagingEntity row,
        ContactSchema? schema,
        CancellationToken cancellationToken)
    {
        var incomingCustomFields = CsvContactFieldMerger.DeserializeCustomFields(row.CustomFieldsJson);
        var contact = new Contact(
            tenantId: tenantId,
            email: email,
            firstName: row.FirstName,
            lastName: row.LastName,
            phoneNumber: row.PhoneNumber,
            company: row.Company,
            jobTitle: row.JobTitle,
            customFields: incomingCustomFields,
            schema: schema);

        await dbContext.Contacts.AddAsync(contact, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return new StagedRowProcessOutcome(RowOutcome.Created);
    }

    private async Task<StagedRowProcessOutcome> HandleDuplicateContactAsync(
        Contact existing,
        CsvImportStagingEntity row,
        DuplicateHandlingMode duplicateMode,
        ContactSchema? schema,
        CancellationToken cancellationToken)
    {
        switch (duplicateMode)
        {
            case DuplicateHandlingMode.SkipAll:
                return new StagedRowProcessOutcome(RowOutcome.Skipped);

            case DuplicateHandlingMode.MergeAll:
                CsvContactFieldMerger.ApplyMerge(existing, row, schema);
                return await SaveUpdatedContactAsync(existing, cancellationToken);

            case DuplicateHandlingMode.ReplaceAll:
                CsvContactFieldMerger.ApplyReplace(existing, row, schema);
                return await SaveUpdatedContactAsync(existing, cancellationToken);

            default:
                return await MarkRowConflictAsync(existing, row, cancellationToken);
        }
    }

    private async Task<StagedRowProcessOutcome> SaveUpdatedContactAsync(Contact existing, CancellationToken cancellationToken)
    {
        dbContext.Contacts.Update(existing);
        await dbContext.SaveChangesAsync(cancellationToken);
        return new StagedRowProcessOutcome(RowOutcome.Updated);
    }

    private async Task<StagedRowProcessOutcome> MarkRowConflictAsync(
        Contact existing,
        CsvImportStagingEntity row,
        CancellationToken cancellationToken)
    {
        var snapshot = CsvContactFieldMerger.ToSnapshot(existing);
        row.Status = CsvImportStagingStatus.Conflict;
        row.ExistingContactId = existing.Id;
        row.ExistingContactSnapshotJson = System.Text.Json.JsonSerializer.Serialize(snapshot, JsonOptions);
        row.ErrorMessage = null;

        var stagingTable = tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportStaging);
        await stagingTable.UpdateEntityAsync(
            row,
            row.ETag == default ? ETag.All : row.ETag,
            TableUpdateMode.Replace,
            cancellationToken);

        return new StagedRowProcessOutcome(RowOutcome.Conflict);
    }

    private async Task<StagedRowProcessOutcome> MarkRowFailedAsync(
        CsvImportStagingEntity row,
        string errorMessage,
        CancellationToken cancellationToken)
    {
        try
        {
            row.Status = CsvImportStagingStatus.Failed;
            row.ErrorMessage = errorMessage.Length > 500 ? errorMessage[..500] : errorMessage;

            var stagingTable = tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportStaging);
            await stagingTable.UpdateEntityAsync(
                row,
                row.ETag == default ? ETag.All : row.ETag,
                TableUpdateMode.Replace,
                cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not persist failed status for row {RowNumber} of job {JobId}.", row.RowNumber, row.JobId);
        }

        return new StagedRowProcessOutcome(RowOutcome.Failed, errorMessage);
    }
}
