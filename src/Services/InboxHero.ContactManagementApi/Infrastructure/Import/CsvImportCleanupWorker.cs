using Azure;
using Azure.Data.Tables;
using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public sealed class CsvImportCleanupWorker(
    IServiceProvider serviceProvider,
    ILogger<CsvImportCleanupWorker> logger) : BackgroundService
{
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(CleanupInterval);

        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await CleanupExpiredJobsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error occurred while cleaning up expired CSV import staging jobs.");
            }
        }
    }

    public async Task<int> CleanupExpiredJobsAsync(CancellationToken cancellationToken = default)
    {
        var tableServiceClient = serviceProvider.GetService<TableServiceClient>();
        if (tableServiceClient is null)
        {
            return 0;
        }

        var jobsTable = tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportJobs);
        var stagingTable = tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportStaging);

        await jobsTable.CreateIfNotExistsAsync(cancellationToken);
        await stagingTable.CreateIfNotExistsAsync(cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var cleanedJobs = 0;

        await foreach (var job in jobsTable.QueryAsync<CsvImportJobEntity>(
            e => e.Status == CsvImportJobStatus.AwaitingConflictResolution,
            cancellationToken: cancellationToken))
        {
            if (job.ExpiresAt >= now)
            {
                continue;
            }

            var stagingPk = CsvImportEntityKeys.StagingPartitionKey(job.TenantId, job.JobId);
            var keysToDelete = new List<(string PartitionKey, string RowKey, ETag ETag)>();

            await foreach (var staged in stagingTable.QueryAsync<CsvImportStagingEntity>(
                e => e.PartitionKey == stagingPk,
                select: [nameof(ITableEntity.PartitionKey), nameof(ITableEntity.RowKey)],
                cancellationToken: cancellationToken))
            {
                keysToDelete.Add((staged.PartitionKey, staged.RowKey, ETag.All));
            }

            if (keysToDelete.Count > 0)
            {
                await AzureTableBatchHelper.SubmitDeleteBatchAsync(stagingTable, keysToDelete, cancellationToken);
            }

            job.Status = CsvImportJobStatus.Completed;
            job.CompletedAt = now;
            await jobsTable.UpdateEntityAsync(job, ETag.All, TableUpdateMode.Replace, cancellationToken);

            cleanedJobs++;
            logger.LogInformation(
                "Cleaned up {RowCount} abandoned CSV conflict staging rows for expired JobId={JobId}, TenantId={TenantId}.",
                keysToDelete.Count, job.JobId, job.TenantId);
        }

        return cleanedJobs;
    }
}
