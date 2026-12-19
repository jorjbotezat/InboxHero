namespace InboxHero.ContactManagementApi.Infrastructure.Import.Actors;

public sealed class CsvImportJobActor : ReceiveActor, IWithTimers
{
    private const int WorkerPoolSize = 5;
    private const int DeleteFlushBatchSize = 50;
    private const int StagingPageSize = 250;
    private const int BackpressureLowWatermark = 50;
    private const int ProgressPublishIntervalRows = 25;
    private static readonly TimeSpan ProgressPublishInterval = TimeSpan.FromMilliseconds(200);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TableServiceClient _tableServiceClient;
    private readonly ICsvImportProgressBroadcaster _broadcaster;
    private readonly ILoggingAdapter _log;
    private readonly CancellationTokenSource _actorCts = new();

    private bool _started;
    private Guid _tenantId;
    private Guid _jobId;
    private CsvImportJobEntity? _jobEntity;
    private DuplicateHandlingMode _duplicateMode;
    private ContactSchema? _schema;
    private IActorRef? _workerPool;
    private IAsyncEnumerator<Page<CsvImportStagingEntity>>? _pageEnumerator;

    private int _totalRows;
    private int _loadedRows;
    private int _processedRows;
    private int _createdCount;
    private int _updatedCount;
    private int _skippedCount;
    private int _conflictCount;
    private int _failedCount;
    private int _lastPublishedRows;
    private DateTimeOffset _lastPublishedAt = DateTimeOffset.MinValue;
    private bool _pageFetchInFlight;
    private bool _stagingExhausted;

    private readonly HashSet<string> _inFlightEmails = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly Dictionary<string, Queue<CsvImportStagingEntity>> _deferredByEmail = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly List<(string PartitionKey, string RowKey, ETag ETag)> _pendingDeletes = [];
    private Task _flushTask = Task.CompletedTask;

    private sealed record JobMetadataLoaded(CsvImportJobEntity? Job, ContactSchema? Schema);

    private sealed record StagingPageLoaded(IReadOnlyList<CsvImportStagingEntity> Rows, bool Exhausted);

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
        Receive<JobMetadataLoaded>(HandleJobMetadataLoaded);
        Receive<StagingPageLoaded>(HandleStagingPageLoaded);
        Receive<StagedRowProcessedResult>(HandleRowProcessed);
        Receive<FlushAndCompleteDone>(done =>
        {
            PublishProgress(done.FinalStatus, force: true);
            Context.Stop(Self);
        });
        Receive<AkkaStatus.Failure>(HandleFailure);
    }

    protected override SupervisorStrategy SupervisorStrategy() =>
        new OneForOneStrategy(
            maxNrOfRetries: 3,
            withinTimeRange: TimeSpan.FromMinutes(1),
            decider: Decider.From(_ => Directive.Restart));

    protected override void PostStop()
    {
        _actorCts.Cancel();
        _actorCts.Dispose();
        DisposePageEnumerator();
        base.PostStop();
    }

    private void HandleStart(StartCsvImportJobMessage msg)
    {
        if (_started)
        {
            return;
        }

        _started = true;
        _tenantId = msg.TenantId;
        _jobId = msg.JobId;

        LoadJobMetadataAsync(msg.TenantId, msg.JobId, _actorCts.Token)
            .PipeTo(Self,
                success: data => data,
                failure: ex => new AkkaStatus.Failure(ex));
    }

    private async Task<JobMetadataLoaded> LoadJobMetadataAsync(
        Guid tenantId,
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var jobsTable = _tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportJobs);
        var job = await TryGetJobAsync(jobsTable, tenantId, jobId, cancellationToken);
        if (job is null || !string.Equals(job.Status, CsvImportJobStatus.Staged, StringComparison.Ordinal))
        {
            return new JobMetadataLoaded(job, null);
        }

        job.Status = CsvImportJobStatus.Processing;
        await jobsTable.UpdateEntityAsync(job, ETag.All, TableUpdateMode.Replace, cancellationToken);

        var schema = await LoadTenantSchemaAsync(tenantId, cancellationToken);
        return new JobMetadataLoaded(job, schema);
    }

    private static async Task<CsvImportJobEntity?> TryGetJobAsync(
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
            return null;
        }
    }

    private async Task<ContactSchema?> LoadTenantSchemaAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContactManagementDbContext>();
        return await db.ContactSchemas.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, cancellationToken);
    }

    private void HandleJobMetadataLoaded(JobMetadataLoaded data)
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
        _totalRows = data.Job.TotalRows;

        _workerPool = Context.ActorOf(
            Props.Create(() => new ContactRowProcessorActor(_scopeFactory))
                .WithRouter(new RoundRobinPool(WorkerPoolSize)),
            "row-processor-pool");

        var stagingTable = _tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportStaging);
        var stagingPk = CsvImportEntityKeys.StagingPartitionKey(_tenantId, _jobId);
        var ct = _actorCts.Token;

        _pageEnumerator = stagingTable
            .QueryAsync<CsvImportStagingEntity>(
                e => e.PartitionKey == stagingPk && e.Status == CsvImportStagingStatus.Pending,
                maxPerPage: StagingPageSize,
                cancellationToken: ct)
            .AsPages(pageSizeHint: StagingPageSize)
            .GetAsyncEnumerator(ct);

        PublishProgress(CsvImportJobStatus.Processing, force: true);
        RequestNextPageIfNeeded();
    }

    private void RequestNextPageIfNeeded()
    {
        if (_stagingExhausted || _pageFetchInFlight || _pageEnumerator is null)
        {
            return;
        }

        if (_loadedRows - _processedRows > BackpressureLowWatermark)
        {
            return;
        }

        _pageFetchInFlight = true;
        FetchNextPageAsync(_pageEnumerator, _actorCts.Token)
            .PipeTo(Self,
                success: page => page,
                failure: ex => new AkkaStatus.Failure(ex));
    }

    private static async Task<StagingPageLoaded> FetchNextPageAsync(
        IAsyncEnumerator<Page<CsvImportStagingEntity>> enumerator,
        CancellationToken cancellationToken)
    {
        while (await enumerator.MoveNextAsync())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = enumerator.Current;
            if (page.Values.Count > 0)
            {
                return new StagingPageLoaded(page.Values, Exhausted: false);
            }
        }

        return new StagingPageLoaded([], Exhausted: true);
    }

    private void HandleStagingPageLoaded(StagingPageLoaded page)
    {
        _pageFetchInFlight = false;

        if (page.Exhausted)
        {
            _stagingExhausted = true;
            DisposePageEnumerator();
            _totalRows = _loadedRows;

            if (_processedRows >= _loadedRows)
            {
                if (_loadedRows == 0)
                {
                    CompleteEmptyJob();
                }
                else
                {
                    FinalizeProcessing();
                }
            }

            return;
        }

        _loadedRows += page.Rows.Count;
        foreach (var row in page.Rows)
        {
            DispatchOrDeferRow(row);
        }

        RequestNextPageIfNeeded();
    }

    private void CompleteEmptyJob()
    {
        var completedSnapshot = CreateJobSnapshot(CsvImportJobStatus.Completed, isComplete: true);
        CompleteJobAsync(completedSnapshot, _actorCts.Token)
            .PipeTo(Self,
                success: () => new FlushAndCompleteDone(CsvImportJobStatus.Completed),
                failure: ex => new AkkaStatus.Failure(ex));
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

        if (_stagingExhausted && _processedRows >= _loadedRows)
        {
            FinalizeProcessing();
            return;
        }

        PublishProgress(CsvImportJobStatus.Processing);
        FlushBatchIfThresholdReached();
        RequestNextPageIfNeeded();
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
        PublishProgress(CsvImportJobStatus.Processing, force: true);

        var deletes = _pendingDeletes.ToArray();
        _pendingDeletes.Clear();

        var finalSnapshot = CreateJobSnapshot(finalStatus, isComplete: true);
        _flushTask = FlushDeletesAndUpdateJobAsync(_flushTask, deletes, finalSnapshot, _actorCts.Token);
        _flushTask.PipeTo(Self,
            success: () => new FlushAndCompleteDone(finalStatus),
            failure: ex => new AkkaStatus.Failure(ex));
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
        _flushTask = FlushDeletesAndUpdateJobAsync(_flushTask, deletes, snapshot, _actorCts.Token);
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
        CsvImportJobEntity jobSnapshot,
        CancellationToken cancellationToken)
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
            await AzureTableBatchHelper.SubmitDeleteBatchAsync(stagingTable, deletes, cancellationToken);
        }

        var jobsTable = _tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportJobs);
        await jobsTable.UpdateEntityAsync(jobSnapshot, ETag.All, TableUpdateMode.Replace, cancellationToken);
    }

    private async Task CompleteJobAsync(CsvImportJobEntity jobSnapshot, CancellationToken cancellationToken)
    {
        var jobsTable = _tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportJobs);
        await jobsTable.UpdateEntityAsync(jobSnapshot, ETag.All, TableUpdateMode.Replace, cancellationToken);
    }

    private void PublishProgress(string status, string? errorMessage = null, bool force = false)
    {
        var now = DateTimeOffset.UtcNow;
        if (!force &&
            _processedRows - _lastPublishedRows < ProgressPublishIntervalRows &&
            now - _lastPublishedAt < ProgressPublishInterval)
        {
            return;
        }

        _lastPublishedRows = _processedRows;
        _lastPublishedAt = now;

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
            now,
            errorMessage));
    }

    private void HandleFailure(AkkaStatus.Failure failure)
    {
        if (failure.Cause is OperationCanceledException && _actorCts.IsCancellationRequested)
        {
            _log.Debug("CSV import job {JobId} canceled during actor shutdown.", _jobId);
            Context.Stop(Self);
            return;
        }

        _log.Error(failure.Cause, "CSV import job {JobId} failed.", _jobId);
        PublishProgress(CsvImportJobStatus.Failed, failure.Cause.Message, force: true);

        if (_jobEntity is not null)
        {
            var failedSnapshot = CreateJobSnapshot(CsvImportJobStatus.Failed, isComplete: true, failure.Cause.Message);
            var jobsTable = _tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportJobs);
            _ = jobsTable.UpdateEntityAsync(failedSnapshot, ETag.All, TableUpdateMode.Replace, CancellationToken.None);
        }

        Context.Stop(Self);
    }

    private void DisposePageEnumerator()
    {
        var enumerator = Interlocked.Exchange(ref _pageEnumerator, null);
        if (enumerator is not null)
        {
            _ = DisposeEnumeratorQuietlyAsync(enumerator);
        }
    }

    private static async Task DisposeEnumeratorQuietlyAsync(IAsyncEnumerator<Page<CsvImportStagingEntity>> enumerator)
    {
        try
        {
            await enumerator.DisposeAsync();
        }
        catch (Exception)
        {
            // Best-effort cleanup on actor shutdown or exhaustion.
        }
    }
}
