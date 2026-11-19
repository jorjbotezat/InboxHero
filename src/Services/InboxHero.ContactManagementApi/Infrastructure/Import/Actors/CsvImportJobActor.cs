using Akka.Actor;
using Akka.Event;
using Akka.Routing;
using Azure;
using Azure.Data.Tables;
using InboxHero.ContactManagementApi.Features.Contacts.Import.Stage;
using InboxHero.ContactManagementApi.Features.Contacts.Import.StreamProgress;
using InboxHero.ContactManagementApi.Infrastructure.Import.Actors.Messages;
using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

namespace InboxHero.ContactManagementApi.Infrastructure.Import.Actors;

public sealed class CsvImportJobActor : ReceiveActor, IWithTimers
{
    private const int WorkerPoolSize = 5;
    private const int DeleteFlushBatchSize = 50;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TableServiceClient _tableServiceClient;
    private readonly ICsvImportProgressBroadcaster _broadcaster;
    private readonly ILoggingAdapter _log;

    private bool _started;
    private Guid _tenantId;
    private Guid _jobId;
    private CsvImportJobEntity? _jobEntity;
    private DuplicateHandlingMode _duplicateMode;
    private ContactSchema? _schema;
    private IActorRef? _workerPool;

    private int _totalRows;
    private int _processedRows;
    private int _createdCount;
    private int _updatedCount;
    private int _skippedCount;
    private int _conflictCount;
    private int _failedCount;

    private readonly HashSet<string> _inFlightEmails = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Queue<CsvImportStagingEntity>> _deferredByEmail = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string PartitionKey, string RowKey, ETag ETag)> _pendingDeletes = [];
    private Task _flushTask = Task.CompletedTask;

    private sealed record JobDataLoaded(
        CsvImportJobEntity? Job,
        ContactSchema? Schema,
        List<CsvImportStagingEntity> PendingRows);

    private sealed record FlushAndCompleteDone(string FinalStatus);

    public ITimerScheduler Timers { get; set; } = null!;

    public CsvImportJobActor(
        IServiceScopeFactory scopeFactory,
        TableServiceClient tableServiceClient,
        ICsvImportProgressBroadcaster broadcaster)
    {
        _scopeFactory = scopeFactory;
        _tableServiceClient = tableServiceClient;
        _broadcaster = broadcaster;
        _log = Context.GetLogger();

        Receive<StartCsvImportJobMessage>(HandleStart);
        Receive<JobDataLoaded>(HandleJobDataLoaded);
        Receive<StagedRowProcessedResult>(HandleRowProcessed);
        Receive<FlushAndCompleteDone>(done =>
        {
            PublishProgress(done.FinalStatus);
            Context.Stop(Self);
        });
        Receive<Status.Failure>(HandleFailure);
    }

    protected override SupervisorStrategy SupervisorStrategy() =>
        new OneForOneStrategy(
            maxNrOfRetries: 3,
            withinTimeRange: TimeSpan.FromMinutes(1),
            decider: Decider.From(_ => Directive.Restart));

    private void HandleStart(StartCsvImportJobMessage msg)
    {
        if (_started)
        {
            return;
        }

        _started = true;
        _tenantId = msg.TenantId;
        _jobId = msg.JobId;

        LoadJobAndRowsAsync(msg.TenantId, msg.JobId)
            .PipeTo(Self,
                success: data => data,
                failure: ex => new Status.Failure(ex));
    }

    private async Task<JobDataLoaded> LoadJobAndRowsAsync(Guid tenantId, Guid jobId)
    {
        var jobsTable = _tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportJobs);
        var job = await TryGetJobAsync(jobsTable, tenantId, jobId);
        if (job is null || !string.Equals(job.Status, CsvImportJobStatus.Staged, StringComparison.Ordinal))
        {
            return new JobDataLoaded(job, null, []);
        }

        job.Status = CsvImportJobStatus.Processing;
        await jobsTable.UpdateEntityAsync(job, ETag.All, TableUpdateMode.Replace);

        var schema = await LoadTenantSchemaAsync(tenantId);
        var pendingRows = await LoadPendingStagingRowsAsync(tenantId, jobId);
        return new JobDataLoaded(job, schema, pendingRows);
    }

    private static async Task<CsvImportJobEntity?> TryGetJobAsync(TableClient jobsTable, Guid tenantId, Guid jobId)
    {
        try
        {
            var resp = await jobsTable.GetEntityAsync<CsvImportJobEntity>(
                CsvImportEntityKeys.JobPartitionKey(tenantId),
                CsvImportEntityKeys.JobRowKey(jobId));
            return resp.Value;
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            return null;
        }
    }

    private async Task<ContactSchema?> LoadTenantSchemaAsync(Guid tenantId)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContactManagementDbContext>();
        return await db.ContactSchemas.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId);
    }

    private async Task<List<CsvImportStagingEntity>> LoadPendingStagingRowsAsync(Guid tenantId, Guid jobId)
    {
        var stagingTable = _tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportStaging);
        var stagingPk = CsvImportEntityKeys.StagingPartitionKey(tenantId, jobId);
        var pendingRows = new List<CsvImportStagingEntity>();

        await foreach (var row in stagingTable.QueryAsync<CsvImportStagingEntity>(
            e => e.PartitionKey == stagingPk && e.Status == CsvImportStagingStatus.Pending))
        {
            pendingRows.Add(row);
        }

        return pendingRows;
    }

    private void HandleJobDataLoaded(JobDataLoaded data)
    {
        if (data.Job is null || !string.Equals(data.Job.Status, CsvImportJobStatus.Processing, StringComparison.Ordinal))
        {
            _log.Debug("CSV import job {JobId} missing or not in Processing state; stopping actor.", _jobId);
            Context.Stop(Self);
            return;
        }

        _jobEntity = data.Job;
        _schema = data.Schema;
        _duplicateMode = Enum.TryParse<DuplicateHandlingMode>(data.Job.DuplicateHandlingMode, ignoreCase: true, out var mode)
            ? mode
            : DuplicateHandlingMode.AskPerContact;

        _totalRows = data.PendingRows.Count;
        if (_totalRows == 0)
        {
            CompleteEmptyJob();
            return;
        }

        StartRowProcessingPool(data.PendingRows);
    }

    private void CompleteEmptyJob()
    {
        var completedSnapshot = CreateJobSnapshot(CsvImportJobStatus.Completed, isComplete: true);
        CompleteJobAsync(completedSnapshot)
            .PipeTo(Self, success: () => new FlushAndCompleteDone(CsvImportJobStatus.Completed), failure: ex => new Status.Failure(ex));
    }

    private void StartRowProcessingPool(IReadOnlyList<CsvImportStagingEntity> pendingRows)
    {
        PublishProgress(CsvImportJobStatus.Processing);

        _workerPool = Context.ActorOf(
            Props.Create(() => new ContactRowProcessorActor(_scopeFactory))
                .WithRouter(new RoundRobinPool(WorkerPoolSize)),
            "row-processor-pool");

        foreach (var row in pendingRows)
        {
            DispatchOrDeferRow(row);
        }
    }

    private void DispatchOrDeferRow(CsvImportStagingEntity row)
    {
        var emailKey = row.Email.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(emailKey) && !_inFlightEmails.Add(emailKey))
        {
            if (!_deferredByEmail.TryGetValue(emailKey, out var queue))
            {
                queue = new Queue<CsvImportStagingEntity>();
                _deferredByEmail[emailKey] = queue;
            }

            queue.Enqueue(row);
            return;
        }

        _workerPool!.Tell(new ProcessStagedRowMessage(_tenantId, _jobId, row, _duplicateMode, _schema));
    }

    private void HandleRowProcessed(StagedRowProcessedResult result)
    {
        _processedRows++;
        RecordOutcome(result);
        ReleaseEmailAndDispatchDeferred(result.NormalizedEmail);

        if (_processedRows >= _totalRows)
        {
            FinalizeProcessing();
            return;
        }

        PublishProgress(CsvImportJobStatus.Processing);
        FlushBatchIfThresholdReached();
    }

    private void RecordOutcome(StagedRowProcessedResult result)
    {
        switch (result.Outcome)
        {
            case RowOutcome.Created:
                _createdCount++;
                _pendingDeletes.Add((CsvImportEntityKeys.StagingPartitionKey(_tenantId, _jobId), result.RowKey, ETag.All));
                break;
            case RowOutcome.Updated:
                _updatedCount++;
                _pendingDeletes.Add((CsvImportEntityKeys.StagingPartitionKey(_tenantId, _jobId), result.RowKey, ETag.All));
                break;
            case RowOutcome.Skipped:
                _skippedCount++;
                _pendingDeletes.Add((CsvImportEntityKeys.StagingPartitionKey(_tenantId, _jobId), result.RowKey, ETag.All));
                break;
            case RowOutcome.Conflict:
                _conflictCount++;
                break;
            case RowOutcome.Failed:
                _failedCount++;
                break;
        }
    }

    private void ReleaseEmailAndDispatchDeferred(string? normalizedEmail)
    {
        if (string.IsNullOrEmpty(normalizedEmail))
        {
            return;
        }

        _inFlightEmails.Remove(normalizedEmail);
        if (!_deferredByEmail.TryGetValue(normalizedEmail, out var queue) || queue.Count == 0)
        {
            return;
        }

        var next = queue.Dequeue();
        if (queue.Count == 0)
        {
            _deferredByEmail.Remove(normalizedEmail);
        }

        DispatchOrDeferRow(next);
    }

    private void FinalizeProcessing()
    {
        var finalStatus = _conflictCount > 0 ? CsvImportJobStatus.AwaitingConflictResolution : CsvImportJobStatus.Completed;
        PublishProgress(CsvImportJobStatus.Processing);

        var deletes = _pendingDeletes.ToArray();
        _pendingDeletes.Clear();

        var finalSnapshot = CreateJobSnapshot(finalStatus, isComplete: true);
        _flushTask = FlushDeletesAndUpdateJobAsync(_flushTask, deletes, finalSnapshot);
        _flushTask.PipeTo(Self,
            success: () => new FlushAndCompleteDone(finalStatus),
            failure: ex => new Status.Failure(ex));
    }

    private void FlushBatchIfThresholdReached()
    {
        if (_pendingDeletes.Count < DeleteFlushBatchSize)
        {
            return;
        }

        var deletes = _pendingDeletes.ToArray();
        _pendingDeletes.Clear();
        var snapshot = CreateJobSnapshot(CsvImportJobStatus.Processing, isComplete: false);
        _flushTask = FlushDeletesAndUpdateJobAsync(_flushTask, deletes, snapshot);
    }

    private CsvImportJobEntity CreateJobSnapshot(string status, bool isComplete, string? errorMessage = null)
    {
        var source = _jobEntity!;
        return new CsvImportJobEntity
        {
            PartitionKey = source.PartitionKey,
            RowKey = source.RowKey,
            ETag = ETag.All,
            TenantId = source.TenantId,
            JobId = source.JobId,
            FileName = source.FileName,
            Status = status,
            DuplicateHandlingMode = source.DuplicateHandlingMode,
            TotalRows = source.TotalRows,
            ProcessedRows = _processedRows,
            CreatedCount = _createdCount,
            UpdatedCount = _updatedCount,
            SkippedCount = _skippedCount,
            ConflictCount = _conflictCount,
            FailedCount = _failedCount,
            ColumnMappingsJson = source.ColumnMappingsJson,
            CreatedAt = source.CreatedAt,
            CompletedAt = isComplete && string.Equals(status, CsvImportJobStatus.Completed, StringComparison.Ordinal)
                ? DateTimeOffset.UtcNow
                : null,
            ExpiresAt = source.ExpiresAt,
            ErrorMessage = errorMessage ?? source.ErrorMessage
        };
    }

    private async Task FlushDeletesAndUpdateJobAsync(
        Task previousFlush,
        (string PartitionKey, string RowKey, ETag ETag)[] deletes,
        CsvImportJobEntity jobSnapshot)
    {
        try
        {
            await previousFlush;
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "Previous flush batch failed for CSV import job {JobId}", _jobId);
        }

        if (deletes.Length > 0)
        {
            var stagingTable = _tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportStaging);
            await AzureTableBatchHelper.SubmitDeleteBatchAsync(stagingTable, deletes);
        }

        var jobsTable = _tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportJobs);
        await jobsTable.UpdateEntityAsync(jobSnapshot, ETag.All, TableUpdateMode.Replace);
    }

    private async Task CompleteJobAsync(CsvImportJobEntity jobSnapshot)
    {
        var jobsTable = _tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportJobs);
        await jobsTable.UpdateEntityAsync(jobSnapshot, ETag.All, TableUpdateMode.Replace);
    }

    private void PublishProgress(string status, string? errorMessage = null)
    {
        _broadcaster.Publish(new CsvImportProgressResponse(
            _jobId,
            _tenantId,
            status,
            _jobEntity?.TotalRows ?? _totalRows,
            _processedRows,
            _createdCount,
            _updatedCount,
            _skippedCount,
            _conflictCount,
            _failedCount,
            DateTimeOffset.UtcNow,
            errorMessage));
    }

    private void HandleFailure(Status.Failure failure)
    {
        _log.Error(failure.Cause, "CSV import job {JobId} failed.", _jobId);
        PublishProgress(CsvImportJobStatus.Failed, failure.Cause.Message);

        if (_jobEntity is not null)
        {
            var failedSnapshot = CreateJobSnapshot(CsvImportJobStatus.Failed, isComplete: true, failure.Cause.Message);
            var jobsTable = _tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportJobs);
            _ = jobsTable.UpdateEntityAsync(failedSnapshot, ETag.All, TableUpdateMode.Replace);
        }

        Context.Stop(Self);
    }
}
