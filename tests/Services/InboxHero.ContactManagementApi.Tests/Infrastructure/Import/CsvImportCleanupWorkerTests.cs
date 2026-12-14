namespace InboxHero.ContactManagementApi.Tests.Infrastructure.Import;

public sealed class CsvImportCleanupWorkerTests
{
    [Fact]
    public async Task CleanupExpiredJobsAsync_MarksExpiredJobsAsExpiredAndDeletesStagingRows()
    {
        var (tableServiceClient, jobs, staging) = CreateInMemoryTables();
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var jobKey = (CsvImportEntityKeys.JobPartitionKey(tenantId), CsvImportEntityKeys.JobRowKey(jobId));
        var stagingPk = CsvImportEntityKeys.StagingPartitionKey(tenantId, jobId);

        jobs[jobKey] = new CsvImportJobEntity
        {
            PartitionKey = jobKey.Item1,
            RowKey = jobKey.Item2,
            TenantId = tenantId,
            JobId = jobId,
            Status = CsvImportJobStatus.AwaitingConflictResolution,
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(-2)
        };

        staging[(stagingPk, CsvImportEntityKeys.StagingRowKey(1))] = new CsvImportStagingEntity
        {
            PartitionKey = stagingPk,
            RowKey = CsvImportEntityKeys.StagingRowKey(1),
            TenantId = tenantId,
            JobId = jobId,
            RowNumber = 1,
            Email = "expired@example.com",
            Status = CsvImportStagingStatus.Conflict
        };

        var worker = CreateWorker(tableServiceClient);

        var cleanedCount = await worker.CleanupExpiredJobsAsync(TestContext.Current.CancellationToken);

        cleanedCount.Should().Be(1);
        jobs[jobKey].Status.Should().Be(CsvImportJobStatus.Expired);
        jobs[jobKey].CompletedAt.Should().NotBeNull();
        staging.Should().BeEmpty();
    }

    [Fact]
    public async Task CleanupExpiredJobsAsync_LeavesNonExpiredJobsUntouched()
    {
        var (tableServiceClient, jobs, staging) = CreateInMemoryTables();
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var jobKey = (CsvImportEntityKeys.JobPartitionKey(tenantId), CsvImportEntityKeys.JobRowKey(jobId));
        var stagingPk = CsvImportEntityKeys.StagingPartitionKey(tenantId, jobId);

        jobs[jobKey] = new CsvImportJobEntity
        {
            PartitionKey = jobKey.Item1,
            RowKey = jobKey.Item2,
            TenantId = tenantId,
            JobId = jobId,
            Status = CsvImportJobStatus.AwaitingConflictResolution,
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(6)
        };

        staging[(stagingPk, CsvImportEntityKeys.StagingRowKey(1))] = new CsvImportStagingEntity
        {
            PartitionKey = stagingPk,
            RowKey = CsvImportEntityKeys.StagingRowKey(1),
            TenantId = tenantId,
            JobId = jobId,
            RowNumber = 1,
            Email = "active@example.com",
            Status = CsvImportStagingStatus.Conflict
        };

        var worker = CreateWorker(tableServiceClient);

        var cleanedCount = await worker.CleanupExpiredJobsAsync(TestContext.Current.CancellationToken);

        cleanedCount.Should().Be(0);
        jobs[jobKey].Status.Should().Be(CsvImportJobStatus.AwaitingConflictResolution);
        jobs[jobKey].CompletedAt.Should().BeNull();
        staging.Should().ContainSingle();
    }

    [Fact]
    public async Task CleanupExpiredJobsAsync_WhenTableServiceClientMissing_ReturnsZero()
    {
        var serviceProvider = new ServiceCollection().BuildServiceProvider();
        var worker = new CsvImportCleanupWorker(serviceProvider, NullLogger<CsvImportCleanupWorker>.Instance);

        var cleanedCount = await worker.CleanupExpiredJobsAsync(TestContext.Current.CancellationToken);

        cleanedCount.Should().Be(0);
    }

    private static CsvImportCleanupWorker CreateWorker(TableServiceClient tableServiceClient)
    {
        var services = new ServiceCollection();
        services.AddSingleton(tableServiceClient);
        return new CsvImportCleanupWorker(
            services.BuildServiceProvider(),
            NullLogger<CsvImportCleanupWorker>.Instance);
    }

    private static (
        TableServiceClient ServiceClient,
        ConcurrentDictionary<(string Pk, string Rk), CsvImportJobEntity> Jobs,
        ConcurrentDictionary<(string Pk, string Rk), CsvImportStagingEntity> Staging) CreateInMemoryTables()
    {
        var jobs = new ConcurrentDictionary<(string Pk, string Rk), CsvImportJobEntity>();
        var staging = new ConcurrentDictionary<(string Pk, string Rk), CsvImportStagingEntity>();

        var jobsTable = CreateJobsTable(jobs);
        var stagingTable = CreateStagingTable(staging);

        var tableServiceClient = Substitute.For<TableServiceClient>();
        tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportJobs).Returns(jobsTable);
        tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportStaging).Returns(stagingTable);

        return (tableServiceClient, jobs, staging);
    }

    private static TableClient CreateJobsTable(ConcurrentDictionary<(string Pk, string Rk), CsvImportJobEntity> jobs)
    {
        var jobsTable = Substitute.For<TableClient>();
        jobsTable.CreateIfNotExistsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Substitute.For<Azure.Response<Azure.Data.Tables.Models.TableItem>>()));

        jobsTable.QueryAsync(
                Arg.Any<Expression<Func<CsvImportJobEntity, bool>>>(),
                Arg.Any<int?>(),
                Arg.Any<IEnumerable<string>?>(),
                Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var predicate = callInfo.Arg<Expression<Func<CsvImportJobEntity, bool>>>().Compile();
                var matches = jobs.Values.Where(predicate).ToList();
                return AsyncPageable<CsvImportJobEntity>.FromPages(
                    [Page<CsvImportJobEntity>.FromValues(matches, null, Substitute.For<Response>())]);
            });

        jobsTable.UpdateEntityAsync(
                Arg.Any<CsvImportJobEntity>(),
                Arg.Any<ETag>(),
                Arg.Any<TableUpdateMode>(),
                Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var entity = callInfo.Arg<CsvImportJobEntity>();
                jobs[(entity.PartitionKey, entity.RowKey)] = entity;
                return Task.FromResult(Substitute.For<Response>());
            });

        return jobsTable;
    }

    private static TableClient CreateStagingTable(ConcurrentDictionary<(string Pk, string Rk), CsvImportStagingEntity> staging)
    {
        var stagingTable = Substitute.For<TableClient>();
        stagingTable.CreateIfNotExistsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Substitute.For<Azure.Response<Azure.Data.Tables.Models.TableItem>>()));

        stagingTable.QueryAsync(
                Arg.Any<Expression<Func<CsvImportStagingEntity, bool>>>(),
                Arg.Any<int?>(),
                Arg.Any<IEnumerable<string>?>(),
                Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var predicate = callInfo.Arg<Expression<Func<CsvImportStagingEntity, bool>>>().Compile();
                var matches = staging.Values.Where(predicate).ToList();
                return AsyncPageable<CsvImportStagingEntity>.FromPages(
                    [Page<CsvImportStagingEntity>.FromValues(matches, null, Substitute.For<Response>())]);
            });

        stagingTable.SubmitTransactionAsync(
                Arg.Any<IEnumerable<TableTransactionAction>>(),
                Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                foreach (var action in callInfo.Arg<IEnumerable<TableTransactionAction>>())
                {
                    if (action.ActionType == TableTransactionActionType.Delete)
                    {
                        staging.TryRemove((action.Entity.PartitionKey, action.Entity.RowKey), out _);
                    }
                }

                IReadOnlyList<Response> emptyResponses = [];
                return Task.FromResult(Response.FromValue(emptyResponses, Substitute.For<Response>()));
            });

        return stagingTable;
    }
}
