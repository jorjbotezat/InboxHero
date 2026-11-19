using Azure;
using Azure.Data.Tables;
using InboxHero.ContactManagementApi.Infrastructure.Import;
using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

namespace InboxHero.ContactManagementApi.Features.Contacts.Import.StreamProgress;

public sealed record StreamCsvImportProgressQuery(Guid TenantId, Guid JobId)
    : IRequest<CsvImportProgressResponse?>;

public sealed class StreamCsvImportProgressQueryHandler(
    TableServiceClient tableServiceClient,
    ICsvImportProgressBroadcaster broadcaster)
    : IRequestHandler<StreamCsvImportProgressQuery, CsvImportProgressResponse?>
{
    public async Task<CsvImportProgressResponse?> Handle(
        StreamCsvImportProgressQuery request,
        CancellationToken cancellationToken)
    {
        var jobsTable = tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportJobs);

        try
        {
            var resp = await jobsTable.GetEntityAsync<CsvImportJobEntity>(
                CsvImportEntityKeys.JobPartitionKey(request.TenantId),
                CsvImportEntityKeys.JobRowKey(request.JobId),
                cancellationToken: cancellationToken);

            var entity = resp.Value;
            var cached = broadcaster.GetLatest(request.TenantId, request.JobId);

            // Prefer the in-memory broadcaster snapshot if it has progressed further than the last ATS flush.
            if (cached is not null && cached.ProcessedRows >= entity.ProcessedRows &&
                (string.Equals(entity.Status, CsvImportJobStatus.Processing, StringComparison.Ordinal) ||
                 string.Equals(entity.Status, CsvImportJobStatus.Staged, StringComparison.Ordinal)))
            {
                return cached;
            }

            return new CsvImportProgressResponse(
                entity.JobId,
                entity.TenantId,
                entity.Status,
                entity.TotalRows,
                entity.ProcessedRows,
                entity.CreatedCount,
                entity.UpdatedCount,
                entity.SkippedCount,
                entity.ConflictCount,
                entity.FailedCount,
                entity.CompletedAt ?? entity.Timestamp ?? DateTimeOffset.UtcNow,
                entity.ErrorMessage);
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            return broadcaster.GetLatest(request.TenantId, request.JobId)
                ?? throw new NotFoundException($"CSV import job {request.JobId} not found.");
        }
    }
}
