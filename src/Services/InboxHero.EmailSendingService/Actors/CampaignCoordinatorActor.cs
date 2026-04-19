namespace InboxHero.EmailSendingService.Actors;

public sealed class CampaignCoordinatorActor : ReceiveActor, IWithTimers
{
    private readonly IRedisContactRepository _repository;
    private readonly TemplateFieldReplacer _templateReplacer;
    private readonly DependencyResolver _resolver;
    private readonly IEmailEventPublisher _eventPublisher;
    private readonly EmailSendingSettings _settings;
    private readonly ILoggingAdapter _log;

    // Campaign state — populated when StartCampaignProcessing is received
    private Guid _campaignId;
    private Guid _tenantId;
    private string? _cacheContactsKey;
    private string? _cachePendingKey;
    private string? _cacheHtmlTemplateKey;
    private string? _cacheMetadataKey;
    private string? _cacheLinksKey;

    // Runtime state
    private Fluid.IFluidTemplate? _parsedTemplate;
    private IReadOnlyList<ExtractedLink>? _links;
    private CachedCampaignMetadata? _metadata;
    private IActorRef? _emailSenderPool;
    private bool _paused;
    private bool _allDispatched;
    private int _totalDispatched;
    private int _totalCompleted;
    private int _emailsSent;
    private int _emailsFailed;
    private int _failureCount;

    private const int MaxFailureRetries = 3;

    public ITimerScheduler Timers { get; set; } = null!;

    // Max in-flight SendEmail messages across the pool.
    // Must accommodate at least one full batch so the pipeline never stalls waiting for
    // a slot before the first claim completes. Uses 4× pool size as a floor so smaller
    // batch sizes also stay well-pipelined.
    private int MaxInFlight => Math.Max(_settings.SenderPoolSize * 4, _settings.BatchSize * 2);
    private int InFlight => _totalDispatched - _totalCompleted;

    // Internal async result messages
    private sealed record CampaignDataLoaded(string? HtmlTemplate, IReadOnlyList<ExtractedLink>? Links, CachedCampaignMetadata? Metadata);
    private sealed record BatchClaimed(IReadOnlyList<ContactSearchDocument> Contacts);
    private sealed record RetryFinish;

    public CampaignCoordinatorActor(
        IRedisContactRepository repository,
        TemplateFieldReplacer templateReplacer,
        IEmailEventPublisher eventPublisher,
        IOptions<EmailSendingSettings> options)
    {
        _log = Context.GetLogger();
        _repository = repository;
        _templateReplacer = templateReplacer;
        _resolver = DependencyResolver.For(Context.System);
        _eventPublisher = eventPublisher;
        _settings = options.Value;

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

        _log.Info("Starting campaign {CampaignId} for tenant {TenantId}", _campaignId, _tenantId);

        LoadCampaignDataAsync()
            .PipeTo(Self,
                success: data => data,
                failure: ex => new Status.Failure(ex));
    }

    private async Task<CampaignDataLoaded> LoadCampaignDataAsync()
    {
        // All three keys are independent — fetch in parallel to save ~2× Redis round-trip time.
        var htmlTask     = _repository.GetHtmlTemplateAsync(_cacheHtmlTemplateKey!);
        var linksTask    = _repository.GetExtractedLinksAsync(_cacheLinksKey!);
        var metadataTask = _repository.GetCampaignMetadataAsync(_cacheMetadataKey!);

        await Task.WhenAll(htmlTask, linksTask, metadataTask);

        return new CampaignDataLoaded(
            await htmlTask,
            await linksTask,
            await metadataTask);
    }

    private void HandleDataLoaded(CampaignDataLoaded data)
    {
        if (data.HtmlTemplate is null || data.Metadata is null)
        {
            _log.Error("Redis data missing for campaign {CampaignId} — template or metadata null; stopping", _campaignId);
            Context.Stop(Self);
            return;
        }

        _parsedTemplate = _templateReplacer.ParseTemplate(data.HtmlTemplate);
        _links = data.Links ?? [];
        _metadata = data.Metadata;

        _emailSenderPool = Context.ActorOf(
            _resolver.Props<EmailSenderActor>().WithRouter(new RoundRobinPool(_settings.SenderPoolSize)),
            "email-sender-pool");

        _log.Info("Campaign {CampaignId} ready — pool {PoolSize}", _campaignId, _settings.SenderPoolSize);
        Self.Tell(new ProcessNextBatch(_campaignId));
    }

    private void HandleProcessNextBatch(ProcessNextBatch _)
    {
        if (_paused || _allDispatched)
        {
            return;
        }

        // Backpressure: don't claim more contacts until the pool has capacity.
        // Keeps actor mailboxes bounded regardless of campaign size.
        if (InFlight >= MaxInFlight)
        {
            return;
        }

        _repository.ClaimNextBatchAsync(_cacheContactsKey!, _cachePendingKey!, _settings.BatchSize)
            .PipeTo(Self,
                success: contacts => new BatchClaimed(contacts),
                failure: ex => new Status.Failure(ex));
    }

    private void HandleBatchClaimed(BatchClaimed msg)
    {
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
        if (result.Success)
        {
            _emailsSent++;
        }
        else
        {
            _emailsFailed++;
        }

        _totalCompleted++;

        // A slot opened — re-trigger the pipeline if we still have contacts to claim
        if (!_allDispatched && InFlight < MaxInFlight)
        {
            Self.Tell(new ProcessNextBatch(_campaignId));
        }

        CheckCompletion();
    }

    private void CheckCompletion()
    {
        if (!_allDispatched || _totalCompleted < _totalDispatched)
        {
            return;
        }

        _log.Info("Campaign {CampaignId} complete — sent {Sent}, failed {Failed}", _campaignId, _emailsSent, _emailsFailed);

        FinishCampaignAsync()
            .PipeTo(Self,
                success: () => PoisonPill.Instance,
                failure: ex => new Status.Failure(ex));
    }

    private async Task FinishCampaignAsync()
    {
        var evt = new CampaignEmailsCompletedEvent(
            _campaignId, _tenantId, _totalDispatched, _emailsSent, _emailsFailed, DateTime.UtcNow);

        await _eventPublisher.PublishCampaignCompletedAsync(evt);
        await _repository.DeleteCampaignCacheAsync(
            _cacheContactsKey!, _cachePendingKey!, _cacheHtmlTemplateKey!, _cacheMetadataKey!, _cacheLinksKey!);
    }

    private void HandleFailure(Status.Failure f)
    {
        _failureCount++;

        if (_parsedTemplate is null)
        {
            _log.Error(f.Cause, "Failed to load campaign data for {CampaignId} — stopping", _campaignId);
            Context.Stop(Self);
            return;
        }

        if (_failureCount > MaxFailureRetries)
        {
            _log.Error(f.Cause, "Max retries ({Max}) exceeded for campaign {CampaignId} — stopping", MaxFailureRetries, _campaignId);
            Context.Stop(Self);
            return;
        }

        var delay = TimeSpan.FromSeconds(Math.Pow(2, _failureCount)); // 2s, 4s, 8s

        if (_allDispatched && _totalCompleted >= _totalDispatched)
        {
            _log.Warning(f.Cause, "FinishCampaignAsync failed for campaign {CampaignId} — retry {Retry}/{Max} in {Delay}s",
                _campaignId, _failureCount, MaxFailureRetries, delay.TotalSeconds);
            Timers.StartSingleTimer("retry-finish", new RetryFinish(), delay);
        }
        else
        {
            _log.Warning(f.Cause, "Async failure for campaign {CampaignId} — retry {Retry}/{Max} in {Delay}s",
                _campaignId, _failureCount, MaxFailureRetries, delay.TotalSeconds);
            Timers.StartSingleTimer("retry-batch", new ProcessNextBatch(_campaignId), delay);
        }
    }

    private void HandleCancel()
    {
        _log.Info("Campaign {CampaignId} cancelled — draining {InFlight} in-flight sends", _campaignId, InFlight);
        _paused = true;
        _allDispatched = true;

        // Do NOT call FinishCampaignAsync() immediately — in-flight SendEmail messages may
        // still be processing. Setting _allDispatched=true means HandleEmailSendResult will
        // call CheckCompletion() after each result, which triggers FinishCampaignAsync() only
        // once _totalCompleted == _totalDispatched (all in-flight work has drained).
        CheckCompletion();
    }
}
