namespace InboxHero.EmailSendingService.Actors;

public sealed class CampaignCoordinatorActor : ReceiveActor, IWithTimers
{
    private readonly IRedisContactRepository _repository;
    private readonly TemplateFieldReplacer _templateReplacer;
    private readonly IEmailEventPublisher _eventPublisher;
    private readonly IOptionsMonitor<EmailSendingSettings> _optionsMonitor;
    private readonly IFeatureManager _featureManager;
    private readonly EmailSendingMetrics _metrics;
    private readonly IOptions<SmtpSettings> _smtpOptions;
    private readonly Akka.Pattern.CircuitBreaker _circuitBreaker;
    private readonly IEmailSmtpClientFactory _defaultSmtpClientFactory;
    private readonly IConfigurationRefresherProvider? _refresherProvider;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILoggingAdapter _log;

    private int _activePoolSize = 50;
    private int _activeBatchSize = 250;

    // Campaign state — populated when StartCampaignProcessing is received
    private Guid _campaignId;
    private Guid _tenantId;
    private string? _cacheContactsKey;
    private string? _cachePendingKey;
    private string? _cacheHtmlTemplateKey;
    private string? _cacheMetadataKey;
    private string? _cacheLinksKey;
    private string? _cacheSegmentedKey;

    // Runtime state
    private Fluid.IFluidTemplate? _parsedTemplate;
    private IReadOnlyList<ExtractedLink>? _links;
    private CachedCampaignMetadata? _metadata;
    private IActorRef? _emailSenderPool;
    private bool _paused;
    private bool _allDispatched;
    private bool _claiming;
    private bool _stopping;
    private int _totalDispatched;
    private int _totalCompleted;
    private int _emailsSent;
    private int _emailsFailed;
    private int _failureCount;
    private readonly List<Guid> _pendingAcks = [];
    private Task _ackTask = Task.CompletedTask;

    private const int MaxFailureRetries = 3;

    public ITimerScheduler Timers { get; set; } = null!;

    // Max in-flight SendEmail messages across the pool.
    // Must accommodate at least one full batch so the pipeline never stalls waiting for
    // a slot before the first claim completes. Uses 4× pool size as a floor so smaller
    // batch sizes also stay well-pipelined.
    private int MaxInFlight => Math.Max(_activePoolSize * 4, _activeBatchSize * 2);
    private int InFlight => _totalDispatched - _totalCompleted;

    // Internal async result messages
    private sealed record CampaignDataLoaded(
        string? HtmlTemplate,
        IReadOnlyList<ExtractedLink>? Links,
        CachedCampaignMetadata? Metadata,
        bool SimulateDelivery,
        bool SimulateEngagement,
        EmailSendingSettings Settings);

    private sealed record BatchClaimed(IReadOnlyList<ContactSearchDocument> Contacts);
    private sealed record RequeueFailedAcks(Guid[] ContactIds);

    private sealed class RetryFinish
    {
        public static readonly RetryFinish Instance = new();
        private RetryFinish() { }
    }

    public CampaignCoordinatorActor(
        IRedisContactRepository repository,
        TemplateFieldReplacer templateReplacer,
        IEmailEventPublisher eventPublisher,
        IOptionsMonitor<EmailSendingSettings> optionsMonitor,
        IFeatureManager featureManager,
        EmailSendingMetrics metrics,
        IOptions<SmtpSettings> smtpOptions,
        Akka.Pattern.CircuitBreaker circuitBreaker,
        IEmailSmtpClientFactory defaultSmtpClientFactory,
        IServiceProvider serviceProvider)
    {
        _log = Context.GetLogger();
        _repository = repository;
        _templateReplacer = templateReplacer;
        _eventPublisher = eventPublisher;
        _optionsMonitor = optionsMonitor;
        _featureManager = featureManager;
        _metrics = metrics;
        _smtpOptions = smtpOptions;
        _circuitBreaker = circuitBreaker;
        _defaultSmtpClientFactory = defaultSmtpClientFactory;
        _serviceProvider = serviceProvider;
        _refresherProvider = serviceProvider.GetService<IConfigurationRefresherProvider>();

        Receive<StartCampaignProcessing>(HandleStart);
        Receive<CampaignDataLoaded>(HandleDataLoaded);
        Receive<ProcessNextBatch>(HandleProcessNextBatch);
        Receive<BatchClaimed>(HandleBatchClaimed);
        Receive<EmailSendResult>(HandleEmailSendResult);
        Receive<PauseCampaignProcessing>(_ => _paused = true);
        Receive<ResumeCampaignProcessing>(_ =>
        {
            _paused = false;
            Self.Tell(new ProcessNextBatch(_campaignId));
        });
        Receive<CancelCampaignProcessing>(_ => HandleCancel());
        Receive<RequeueFailedAcks>(msg => _pendingAcks.AddRange(msg.ContactIds));
        Receive<RetryFinish>(_ => CheckCompletion());
        Receive<Status.Failure>(HandleFailure);
    }

    // EmailSenderActor catches everything and always returns a result — Restart is a safety net
    // for any genuinely unexpected actor-level failure (e.g. OOM). Never escalate: escalation
    // would restart *this* coordinator, losing all dispatch state and hanging the campaign.
    protected override SupervisorStrategy SupervisorStrategy() =>
        new OneForOneStrategy(
            maxNrOfRetries: 3,
            withinTimeRange: TimeSpan.FromMinutes(1),
            decider: Decider.From(_ => Directive.Restart));

    private void HandleStart(StartCampaignProcessing msg)
    {
        _campaignId = msg.CampaignId;
        _tenantId = msg.TenantId;
        _cacheContactsKey = msg.CacheContactsKey;
        _cachePendingKey = msg.CacheContactsPendingKey;
        _cacheHtmlTemplateKey = msg.CacheHtmlTemplateKey;
        _cacheMetadataKey = msg.CacheMetadataKey;
        _cacheLinksKey = msg.CacheLinksKey;
        _cacheSegmentedKey = msg.CacheSegmentedKey;

        _log.Info("Starting campaign {CampaignId} for tenant {TenantId}", _campaignId, _tenantId);

        LoadCampaignDataAsync()
            .PipeTo(Self,
                success: data => data,
                failure: ex => new Status.Failure(ex));
    }

    private async Task<CampaignDataLoaded> LoadCampaignDataAsync()
    {
        // Refresh configuration if provider available (best-effort, 2-second timeout)
        if (_refresherProvider is not null)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                foreach (var refresher in _refresherProvider.Refreshers)
                {
                    await refresher.TryRefreshAsync(cts.Token);
                }
            }
            catch (Exception ex)
            {
                _log.Warning(ex, "Best-effort App Configuration refresh timed out or failed before campaign start");
            }
        }

        var simulateDelivery = await _featureManager.IsEnabledAsync(FeatureFlags.SimulateEmailDelivery);
        var simulateEngagement = simulateDelivery && await _featureManager.IsEnabledAsync(FeatureFlags.SimulateEngagement);
        var currentSettings = _optionsMonitor.CurrentValue;

        // Requeue any orphaned in-flight contacts alongside fetching template, links, and metadata.
        var requeueTask = _repository.RequeueInFlightContactsAsync(_cachePendingKey!);
        var htmlTask = _repository.GetHtmlTemplateAsync(_cacheHtmlTemplateKey!);
        var linksTask = _repository.GetExtractedLinksAsync(_cacheLinksKey!);
        var metadataTask = _repository.GetCampaignMetadataAsync(_cacheMetadataKey!);

        await Task.WhenAll(requeueTask, htmlTask, linksTask, metadataTask);
        var requeuedCount = await requeueTask;
        if (requeuedCount > 0)
        {
            _log.Info("Requeued {Count} orphaned in-flight contacts for campaign {CampaignId}", requeuedCount, _campaignId);
        }

        return new CampaignDataLoaded(
            await htmlTask,
            await linksTask,
            await metadataTask,
            simulateDelivery,
            simulateEngagement,
            currentSettings);
    }

    private void HandleDataLoaded(CampaignDataLoaded data)
    {
        if (data.HtmlTemplate is null || data.Metadata is null)
        {
            _log.Error("Redis data missing for campaign {CampaignId} — template or metadata null; stopping", _campaignId);
            FailAndStop("Campaign template or metadata missing from Redis cache.");
            return;
        }

        var settings = data.Settings;
        _activePoolSize = Math.Max(1, data.SimulateDelivery ? settings.Simulation.SenderPoolSize : settings.SenderPoolSize);
        _activeBatchSize = Math.Max(1, data.SimulateDelivery ? settings.Simulation.BatchSize : settings.BatchSize);

        _parsedTemplate = _templateReplacer.ParseTemplate(data.HtmlTemplate);
        _links = data.Links ?? [];
        _metadata = data.Metadata;

        LogCampaignMode(data);
        _emailSenderPool = CreateEmailSenderPool(data);

        _log.Info("Campaign {CampaignId} ready — pool {PoolSize}", _campaignId, _activePoolSize);
        Self.Tell(new ProcessNextBatch(_campaignId));
    }

    private void LogCampaignMode(CampaignDataLoaded data)
    {
        if (data.SimulateDelivery)
        {
            _log.Info(
                "Campaign {CampaignId} running in SIMULATED mode (PoolSize: {PoolSize}, BatchSize: {BatchSize}, LatencyMs: {LatencyMs}, FailureRate: {FailureRate:P1}, SimulateEngagement: {SimulateEngagement})",
                _campaignId,
                _activePoolSize,
                _activeBatchSize,
                data.Settings.Simulation.LatencyMs,
                data.Settings.Simulation.FailureRate,
                data.SimulateEngagement);
        }
        else
        {
            _log.Info(
                "Campaign {CampaignId} running in REAL SMTP (Mailpit) mode (PoolSize: {PoolSize}, BatchSize: {BatchSize})",
                _campaignId,
                _activePoolSize,
                _activeBatchSize);
        }
    }

    private IActorRef CreateEmailSenderPool(CampaignDataLoaded data)
    {
        IEmailSmtpClientFactory smtpFactory = data.SimulateDelivery
            ? new SimulatedEmailSmtpClientFactory(data.Settings.Simulation)
            : _defaultSmtpClientFactory;

        var trackingClient = _serviceProvider.GetService<TrackingSimulation.TrackingSimulationClient>();
        var signer = _serviceProvider.GetService<TrackingUrlSigner>();

        IEngagementSimulator? engagementSimulator = data.SimulateEngagement && trackingClient is not null && signer is not null
            ? new SimulatedEngagementGenerator(trackingClient, signer, data.Settings.Simulation)
            : null;

        return Context.ActorOf(
            Props.Create(() => new EmailSenderActor(
                _smtpOptions,
                _templateReplacer,
                _eventPublisher,
                _circuitBreaker,
                _metrics,
                smtpFactory,
                engagementSimulator))
            .WithRouter(new RoundRobinPool(_activePoolSize)),
            "email-sender-pool");
    }

    private void HandleProcessNextBatch(ProcessNextBatch _)
    {
        if (_paused || _allDispatched || _claiming || _stopping)
        {
            return;
        }

        // Backpressure: don't claim more contacts until the pool has capacity.
        // Keeps actor mailboxes bounded regardless of campaign size.
        if (InFlight >= MaxInFlight)
        {
            return;
        }

        _claiming = true;
        _repository.ClaimNextBatchAsync(_cacheContactsKey!, _cachePendingKey!, _activeBatchSize)
            .PipeTo(Self,
                success: contacts => new BatchClaimed(contacts),
                failure: ex => new Status.Failure(ex));
    }

    private void HandleBatchClaimed(BatchClaimed msg)
    {
        _claiming = false;

        if (msg.Contacts.Count == 0)
        {
            _allDispatched = true;
            _log.Info("All contacts dispatched for campaign {CampaignId} — total {Total}", _campaignId, _totalDispatched);
            CheckCompletion();
            return;
        }

        foreach (var contact in msg.Contacts)
        {
            _totalDispatched++;
            _metrics.RecordInFlight(1);
            _emailSenderPool!.Tell(new SendEmail(
                _campaignId, _tenantId, contact,
                _metadata!.FromName, _metadata.FromEmail, _metadata.Subject,
                _parsedTemplate!, _links!));
        }

        // Continue pipeline only if there's still capacity — otherwise HandleEmailSendResult drives it
        if (InFlight < MaxInFlight)
        {
            Self.Tell(new ProcessNextBatch(_campaignId));
        }
    }

    private void HandleEmailSendResult(EmailSendResult result)
    {
        _metrics.RecordInFlight(-1);

        if (result.Success)
        {
            _emailsSent++;
        }
        else
        {
            _emailsFailed++;
        }

        _totalCompleted++;

        _pendingAcks.Add(result.ContactId);
        if (_pendingAcks.Count >= _activeBatchSize || InFlight == 0)
        {
            FlushPendingAcks();
        }

        // A slot opened — re-trigger the pipeline if we still have contacts to claim
        if (!_allDispatched && InFlight < MaxInFlight)
        {
            Self.Tell(new ProcessNextBatch(_campaignId));
        }

        CheckCompletion();
    }

    private void FlushPendingAcks()
    {
        if (_pendingAcks.Count == 0)
        {
            return;
        }

        var toAck = _pendingAcks.ToArray();
        _pendingAcks.Clear();

        var pendingKey = _cachePendingKey!;
        var self = Self;
        var previousTask = _ackTask;
        _ackTask = AcknowledgeBatchAsync(previousTask, pendingKey, toAck, self);
    }

    private async Task AcknowledgeBatchAsync(Task previousTask, string pendingKey, Guid[] contactIds, IActorRef self)
    {
        try
        {
            await previousTask;
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "Previous acknowledgment failed for campaign {CampaignId}", _campaignId);
        }

        try
        {
            await _repository.AcknowledgeContactsAsync(pendingKey, contactIds);
        }
        catch (Exception)
        {
            self.Tell(new RequeueFailedAcks(contactIds));
            throw;
        }
    }

    private void CheckCompletion()
    {
        if (!_allDispatched || _totalCompleted < _totalDispatched)
        {
            return;
        }

        _log.Info("Campaign {CampaignId} complete — sent {Sent}, failed {Failed}", _campaignId, _emailsSent, _emailsFailed);

        FlushPendingAcks();
        var ackTask = _ackTask;

        FinishCampaignAsync(ackTask)
            .PipeTo(Self,
                success: () => PoisonPill.Instance,
                failure: ex => new Status.Failure(ex));
    }

    private async Task FinishCampaignAsync(Task pendingAckTask)
    {
        await pendingAckTask;

        var evt = new CampaignEmailsCompletedEvent(
            _campaignId, _tenantId, _totalDispatched, _emailsSent, _emailsFailed, DateTime.UtcNow);

        await _eventPublisher.PublishCampaignCompletedAsync(evt);
        await _repository.DeleteCampaignCacheAsync(
            _cacheContactsKey!, _cachePendingKey!, _cacheHtmlTemplateKey!, _cacheMetadataKey!, _cacheLinksKey!, _cacheSegmentedKey);
    }

    private void HandleFailure(Status.Failure f)
    {
        _claiming = false;
        _failureCount++;

        if (_parsedTemplate is null)
        {
            _log.Error(f.Cause, "Failed to load campaign data for {CampaignId} — stopping", _campaignId);
            FailAndStop($"Failed to load campaign data: {f.Cause.Message}");
            return;
        }

        if (_failureCount > MaxFailureRetries)
        {
            _log.Error(f.Cause, "Max retries ({Max}) exceeded for campaign {CampaignId} — stopping", MaxFailureRetries, _campaignId);
            FailAndStop($"Exceeded {MaxFailureRetries} consecutive processing failures: {f.Cause.Message}");
            return;
        }

        var delay = TimeSpan.FromSeconds(Math.Pow(2, _failureCount)); // 2s, 4s, 8s

        if (_allDispatched && _totalCompleted >= _totalDispatched)
        {
            _log.Warning(f.Cause, "FinishCampaignAsync failed for campaign {CampaignId} — retry {Retry}/{Max} in {Delay}s",
                _campaignId, _failureCount, MaxFailureRetries, delay.TotalSeconds);
            Timers.StartSingleTimer("retry-finish", RetryFinish.Instance, delay);
        }
        else
        {
            _log.Warning(f.Cause, "Async failure for campaign {CampaignId} — retry {Retry}/{Max} in {Delay}s",
                _campaignId, _failureCount, MaxFailureRetries, delay.TotalSeconds);
            Timers.StartSingleTimer("retry-batch", new ProcessNextBatch(_campaignId), delay);
        }
    }

    private void FailAndStop(string reason)
    {
        if (_stopping)
        {
            return;
        }

        _stopping = true;
        FailAndCleanupAsync(reason)
            .PipeTo(Self,
                success: () => PoisonPill.Instance,
                failure: _ => PoisonPill.Instance);
    }

    private async Task FailAndCleanupAsync(string reason)
    {
        try
        {
            var evt = new CampaignFailedEvent(_campaignId, _tenantId, reason, DateTime.UtcNow);
            await _eventPublisher.PublishCampaignFailedAsync(evt);
        }
        catch (Exception ex)
        {
            _log.Error(ex, "Failed to publish CampaignFailedEvent for campaign {CampaignId}", _campaignId);
        }

        await CleanupCacheSafeAsync();
    }

    private void HandleCancel()
    {
        _claiming = false;
        _log.Info("Campaign {CampaignId} cancelled — draining {InFlight} in-flight sends", _campaignId, InFlight);
        _paused = true;
        _allDispatched = true;

        // Do NOT call FinishCampaignAsync() immediately — in-flight SendEmail messages may
        // still be processing. Setting _allDispatched=true means HandleEmailSendResult will
        // call CheckCompletion() after each result, which triggers FinishCampaignAsync() only
        // once _totalCompleted == _totalDispatched (all in-flight work has drained).
        CheckCompletion();
    }

    private async Task CleanupCacheSafeAsync()
    {
        if (_cacheContactsKey is null || _cachePendingKey is null ||
            _cacheHtmlTemplateKey is null || _cacheMetadataKey is null ||
            _cacheLinksKey is null)
        {
            return;
        }

        try
        {
            await _repository.DeleteCampaignCacheAsync(
                _cacheContactsKey,
                _cachePendingKey,
                _cacheHtmlTemplateKey,
                _cacheMetadataKey,
                _cacheLinksKey,
                _cacheSegmentedKey);
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "Best-effort cache cleanup failed while stopping campaign {CampaignId}", _campaignId);
        }
    }

    protected override void PostStop()
    {
        var remainingInFlight = _totalDispatched - _totalCompleted;
        if (remainingInFlight > 0)
        {
            _metrics.RecordInFlight(-remainingInFlight);
        }
        base.PostStop();
    }
}
