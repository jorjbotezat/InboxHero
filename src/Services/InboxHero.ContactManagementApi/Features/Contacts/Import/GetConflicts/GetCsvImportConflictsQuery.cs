using System.Text.Json;
using Azure;
using Azure.Data.Tables;
using InboxHero.ContactManagementApi.Infrastructure.Import;
using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

namespace InboxHero.ContactManagementApi.Features.Contacts.Import.GetConflicts;

public sealed record GetCsvImportConflictsQuery(
    Guid TenantId,
    Guid JobId,
    int Page = 1,
    int PageSize = 50
) : IRequest<CsvImportConflictsResponse>;

public sealed class GetCsvImportConflictsQueryHandler(TableServiceClient tableServiceClient)
    : IRequestHandler<GetCsvImportConflictsQuery, CsvImportConflictsResponse>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<CsvImportConflictsResponse> Handle(
        GetCsvImportConflictsQuery request,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 200);

        await EnsureJobExistsAsync(request.TenantId, request.JobId, cancellationToken);

        var ordered = await LoadOrderedConflictsAsync(request.TenantId, request.JobId, cancellationToken);

        var paged = ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(MapToConflictRow)
            .ToList();

        return new CsvImportConflictsResponse(
            request.JobId,
            ordered.Count,
            page,
            pageSize,
            paged);
    }

    private async Task EnsureJobExistsAsync(Guid tenantId, Guid jobId, CancellationToken cancellationToken)
    {
        var jobsTable = tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportJobs);
        try
        {
            await jobsTable.GetEntityAsync<CsvImportJobEntity>(
                CsvImportEntityKeys.JobPartitionKey(tenantId),
                CsvImportEntityKeys.JobRowKey(jobId),
                cancellationToken: cancellationToken);
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            throw new NotFoundException($"CSV import job {jobId} not found.");
        }
    }

    private async Task<List<CsvImportStagingEntity>> LoadOrderedConflictsAsync(
        Guid tenantId,
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var stagingTable = tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportStaging);
        var stagingPk = CsvImportEntityKeys.StagingPartitionKey(tenantId, jobId);

        var conflictEntities = new List<CsvImportStagingEntity>();
        await foreach (var entity in stagingTable.QueryAsync<CsvImportStagingEntity>(
            e => e.PartitionKey == stagingPk && e.Status == CsvImportStagingStatus.Conflict,
            cancellationToken: cancellationToken))
        {
            conflictEntities.Add(entity);
        }

        return conflictEntities
            .OrderBy(c => c.RowNumber)
            .ToList();
    }

    private static CsvImportConflictRowItem MapToConflictRow(CsvImportStagingEntity entity)
    {
        ContactFieldSnapshotItem? existingSnapshot = null;
        if (!string.IsNullOrWhiteSpace(entity.ExistingContactSnapshotJson))
        {
            existingSnapshot = JsonSerializer.Deserialize<ContactFieldSnapshotItem>(
                entity.ExistingContactSnapshotJson,
                JsonOptions);
        }

        return new CsvImportConflictRowItem(
            entity.RowNumber,
            entity.Email,
            entity.ExistingContactId,
            existingSnapshot,
            CsvContactFieldMerger.ToSnapshot(entity));
    }
}
