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

        var jobsTable = tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportJobs);
        try
        {
            await jobsTable.GetEntityAsync<CsvImportJobEntity>(
                CsvImportEntityKeys.JobPartitionKey(request.TenantId),
                CsvImportEntityKeys.JobRowKey(request.JobId),
                cancellationToken: cancellationToken);
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            throw new NotFoundException($"CSV import job {request.JobId} not found.");
        }

        var stagingTable = tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportStaging);
        var stagingPk = CsvImportEntityKeys.StagingPartitionKey(request.TenantId, request.JobId);

        var conflictEntities = new List<CsvImportStagingEntity>();
        await foreach (var entity in stagingTable.QueryAsync<CsvImportStagingEntity>(
            e => e.PartitionKey == stagingPk && e.Status == CsvImportStagingStatus.Conflict,
            cancellationToken: cancellationToken))
        {
            conflictEntities.Add(entity);
        }

        var ordered = conflictEntities
            .OrderBy(c => c.RowNumber)
            .ToList();

        var paged = ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(entity =>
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
            })
            .ToList();

        return new CsvImportConflictsResponse(
            request.JobId,
            ordered.Count,
            page,
            pageSize,
            paged);
    }
}
