using Azure;
using Azure.Data.Tables;
using InboxHero.ContactManagementApi.Features.Contacts.Import.Stage;
using InboxHero.ContactManagementApi.Features.Contacts.Import.StreamProgress;
using InboxHero.ContactManagementApi.Infrastructure.Import;
using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

namespace InboxHero.ContactManagementApi.Features.Contacts.Import.ResolveConflicts;

public sealed record ResolveCsvImportConflictsCommand(
    Guid TenantId,
    Guid JobId,
    IReadOnlyList<CsvConflictDecisionItem> Decisions,
    CsvConflictResolutionAction? ApplyToAllAction = null
) : IRequest<CsvImportJobResponse>;

public sealed class ResolveCsvImportConflictsCommandHandler(
    ContactManagementDbContext dbContext,
    TableServiceClient tableServiceClient,
    ICsvImportProgressBroadcaster broadcaster)
    : IRequestHandler<ResolveCsvImportConflictsCommand, CsvImportJobResponse>
{
    public async Task<CsvImportJobResponse> Handle(
        ResolveCsvImportConflictsCommand request,
        CancellationToken cancellationToken)
    {
        var jobsTable = tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportJobs);
        var stagingTable = tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportStaging);

        var job = await LoadJobAsync(jobsTable, request.TenantId, request.JobId, cancellationToken);
        var conflictRows = await LoadConflictRowsAsync(stagingTable, request.TenantId, request.JobId, cancellationToken);

        if (conflictRows.Count == 0)
        {
            return await CompleteJobWithoutConflictsAsync(jobsTable, job, cancellationToken);
        }

        var decisionByRow = (request.Decisions ?? [])
            .GroupBy(d => d.RowNumber)
            .ToDictionary(g => g.Key, g => g.Last().Action);

        var schema = await dbContext.ContactSchemas.AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == request.TenantId, cancellationToken);

        var keysToDelete = await ApplyConflictDecisionsAsync(
            request, job, conflictRows, decisionByRow, schema, cancellationToken);

        if (keysToDelete.Count > 0)
        {
            await AzureTableBatchHelper.SubmitDeleteBatchAsync(stagingTable, keysToDelete, cancellationToken);
        }

        return await FinalizeJobAsync(jobsTable, job, conflictRows.Count - keysToDelete.Count, cancellationToken);
    }

    private static async Task<CsvImportJobEntity> LoadJobAsync(
        TableClient jobsTable,
        Guid tenantId,
        Guid jobId,
        CancellationToken cancellationToken)
    {
        try
        {
            var resp = await jobsTable.GetEntityAsync<CsvImportJobEntity>(
                CsvImportEntityKeys.JobPartitionKey(tenantId),
                CsvImportEntityKeys.JobRowKey(jobId),
                cancellationToken: cancellationToken);
            return resp.Value;
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            throw new NotFoundException($"CSV import job {jobId} not found.");
        }
    }

    private static async Task<List<CsvImportStagingEntity>> LoadConflictRowsAsync(
        TableClient stagingTable,
        Guid tenantId,
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var stagingPk = CsvImportEntityKeys.StagingPartitionKey(tenantId, jobId);
        var conflictRows = new List<CsvImportStagingEntity>();

        await foreach (var row in stagingTable.QueryAsync<CsvImportStagingEntity>(
            e => e.PartitionKey == stagingPk && e.Status == CsvImportStagingStatus.Conflict,
            cancellationToken: cancellationToken))
        {
            conflictRows.Add(row);
        }

        return conflictRows;
    }

    private async Task<CsvImportJobResponse> CompleteJobWithoutConflictsAsync(
        TableClient jobsTable,
        CsvImportJobEntity job,
        CancellationToken cancellationToken)
    {
        job.ConflictCount = 0;
        job.Status = CsvImportJobStatus.Completed;
        job.CompletedAt ??= DateTimeOffset.UtcNow;
        await jobsTable.UpdateEntityAsync(job, ETag.All, TableUpdateMode.Replace, cancellationToken);
        PublishProgress(job);
        return CsvContactFieldMerger.ToJobResponse(job);
    }

    private async Task<List<(string PartitionKey, string RowKey, ETag ETag)>> ApplyConflictDecisionsAsync(
        ResolveCsvImportConflictsCommand request,
        CsvImportJobEntity job,
        List<CsvImportStagingEntity> conflictRows,
        IReadOnlyDictionary<int, CsvConflictResolutionAction> decisionByRow,
        ContactSchema? schema,
        CancellationToken cancellationToken)
    {
        var keysToDelete = new List<(string PartitionKey, string RowKey, ETag ETag)>();

        foreach (var row in conflictRows.OrderBy(r => r.RowNumber))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var action = ResolveRowAction(row.RowNumber, decisionByRow, request.ApplyToAllAction);
            if (!action.HasValue)
            {
                continue;
            }

            await ApplySingleConflictActionAsync(request.TenantId, job, row, action.Value, schema, cancellationToken);
            job.ConflictCount = Math.Max(0, job.ConflictCount - 1);
            keysToDelete.Add((row.PartitionKey, row.RowKey, ETag.All));
            PublishProgress(job);
        }

        return keysToDelete;
    }

    private static CsvConflictResolutionAction? ResolveRowAction(
        int rowNumber,
        IReadOnlyDictionary<int, CsvConflictResolutionAction> decisionByRow,
        CsvConflictResolutionAction? applyToAllAction) =>
        decisionByRow.TryGetValue(rowNumber, out var explicitAction) ? explicitAction : applyToAllAction;

    private async Task ApplySingleConflictActionAsync(
        Guid tenantId,
        CsvImportJobEntity job,
        CsvImportStagingEntity row,
        CsvConflictResolutionAction action,
        ContactSchema? schema,
        CancellationToken cancellationToken)
    {
        if (action == CsvConflictResolutionAction.Skip)
        {
            job.SkippedCount++;
            return;
        }

        var existing = await FindExistingContactAsync(tenantId, row, cancellationToken);
        if (existing is null)
        {
            var created = CreateContactFromRow(tenantId, row, schema);
            await dbContext.Contacts.AddAsync(created, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            job.CreatedCount++;
            return;
        }

        if (action == CsvConflictResolutionAction.Merge)
        {
            CsvContactFieldMerger.ApplyMerge(existing, row, schema);
        }
        else
        {
            CsvContactFieldMerger.ApplyReplace(existing, row, schema);
        }

        dbContext.Contacts.Update(existing);
        await dbContext.SaveChangesAsync(cancellationToken);
        job.UpdatedCount++;
    }

    private static Contact CreateContactFromRow(Guid tenantId, CsvImportStagingEntity row, ContactSchema? schema) =>
        new(
            tenantId: tenantId,
            email: new EmailAddress(row.Email.Trim()),
            firstName: row.FirstName,
            lastName: row.LastName,
            phoneNumber: row.PhoneNumber,
            company: row.Company,
            jobTitle: row.JobTitle,
            customFields: CsvContactFieldMerger.DeserializeCustomFields(row.CustomFieldsJson),
            schema: schema);

    private async Task<CsvImportJobResponse> FinalizeJobAsync(
        TableClient jobsTable,
        CsvImportJobEntity job,
        int remainingConflicts,
        CancellationToken cancellationToken)
    {
        job.ConflictCount = Math.Max(0, remainingConflicts);
        if (job.ConflictCount == 0)
        {
            job.Status = CsvImportJobStatus.Completed;
            job.CompletedAt = DateTimeOffset.UtcNow;
        }
        else
        {
            job.Status = CsvImportJobStatus.AwaitingConflictResolution;
        }

        await jobsTable.UpdateEntityAsync(job, ETag.All, TableUpdateMode.Replace, cancellationToken);
        PublishProgress(job);
        return CsvContactFieldMerger.ToJobResponse(job);
    }

    private async Task<Contact?> FindExistingContactAsync(
        Guid tenantId,
        CsvImportStagingEntity row,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Contacts.AsQueryable();
        if (dbContext.Database.IsCosmos())
        {
            query = query.WithPartitionKey(tenantId);
        }

        if (row.ExistingContactId.HasValue && row.ExistingContactId.Value != Guid.Empty)
        {
            var byId = await query.FirstOrDefaultAsync(
                c => c.Id == row.ExistingContactId.Value && c.TenantId == tenantId,
                cancellationToken);
            if (byId is not null)
            {
                return byId;
            }
        }

        var email = new EmailAddress(row.Email.Trim());
        return await query.FirstOrDefaultAsync(
            c => c.TenantId == tenantId && c.Email == email,
            cancellationToken);
    }

    private void PublishProgress(CsvImportJobEntity job)
    {
        broadcaster.Publish(new CsvImportProgressResponse(
            job.JobId,
            job.TenantId,
            job.Status,
            job.TotalRows,
            job.ProcessedRows,
            job.CreatedCount,
            job.UpdatedCount,
            job.SkippedCount,
            job.ConflictCount,
            job.FailedCount,
            DateTimeOffset.UtcNow,
            job.ErrorMessage));
    }
}
