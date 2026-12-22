namespace InboxHero.EmailSendingService.Actors;

public sealed class JourneyBatchWorkerActor : ReceiveActor
{
    private readonly ProcessJourneyEmailBatch _batch;
    private readonly IRedisContactRepository _redisRepo;
    private readonly IEmailEventPublisher _eventPublisher;
    private readonly TemplateFieldReplacer _templateReplacer;
    private readonly IJourneyStepCacheHydrator _cacheHydrator;
    private readonly EmailSendingSettings _settings;
    private readonly ILoggingAdapter _log;
    private readonly CancellationTokenSource _cts = new();

    private IActorRef _senderPool = ActorRefs.Nobody;
    private IFluidTemplate? _parsedTemplate;
    private CachedCampaignMetadata? _metadata;
    private IReadOnlyList<ExtractedLink> _links = [];
    private bool _initialized;
    private int _inFlightCount;
    private int _emailsSent;
    private int _emailsFailed;
    private readonly List<Guid> _batchAckIds = [];

    private sealed record BatchInitResult(
        IFluidTemplate? ParsedTemplate,
        CachedCampaignMetadata? Metadata,
        IReadOnlyList<ExtractedLink> Links,
        string? Error = null);

    private sealed record BatchClaimed(IReadOnlyList<JourneyBatchContactItem> Items, string? Error = null);

    private sealed class BatchFinalized
    {
        public static readonly BatchFinalized Instance = new();
        private BatchFinalized() { }
    }

    public JourneyBatchWorkerActor(
        ProcessJourneyEmailBatch batch,
        IRedisContactRepository redisRepo,
        IEmailEventPublisher eventPublisher,
        TemplateFieldReplacer templateReplacer,
        IJourneyStepCacheHydrator cacheHydrator,
        IOptions<EmailSendingSettings> settings)
    {
        _batch = batch;
        _redisRepo = redisRepo;
        _eventPublisher = eventPublisher;
        _templateReplacer = templateReplacer;
        _cacheHydrator = cacheHydrator;
        _settings = settings.Value;
        _log = Context.GetLogger();

        Receive<ProcessNextBatch>(_ => HandleProcessNextBatch());
        Receive<BatchInitResult>(HandleInitResult);
        Receive<BatchClaimed>(HandleBatchClaimed);
        Receive<EmailSendResult>(HandleEmailSendResult);
        Receive<BatchFinalized>(_ => Context.Stop(Self));
    }

    protected override void PostStop()
    {
        _cts.Cancel();
        _cts.Dispose();
        base.PostStop();
    }

    private void HandleProcessNextBatch()
    {
        if (!_initialized)
        {
            InitializeAsync(_cts.Token).PipeTo(Self);
            return;
        }

        ClaimNextBatchAsync(_cts.Token).PipeTo(Self);
    }

    private void HandleInitResult(BatchInitResult result)
    {
        if (result.Error is not null || result.ParsedTemplate is null || result.Metadata is null)
        {
            _log.Error("Failed to initialize journey batch {BatchId}: {Error}", _batch.BatchId, result.Error);
            Context.Stop(Self);
            return;
        }

        _parsedTemplate = result.ParsedTemplate;
        _metadata = result.Metadata;
        _links = result.Links;
        _initialized = true;

        var resolver = DependencyResolver.For(Context.System);
        var poolSize = Math.Clamp(_batch.RecipientCount, 1, Math.Max(1, _settings.SenderPoolSize));
        _senderPool = Context.ActorOf(
            resolver.Props<EmailSenderActor>().WithRouter(new RoundRobinPool(poolSize)),
            "journey-sender-pool");

        ClaimNextBatchAsync(_cts.Token).PipeTo(Self);
    }

    private void HandleBatchClaimed(BatchClaimed claimed)
    {
        if (claimed.Error is not null)
        {
            _log.Error("Failed to claim journey batch {BatchId}: {Error}", _batch.BatchId, claimed.Error);
            Context.Stop(Self);
            return;
        }

        if (claimed.Items.Count == 0)
        {
            FinalizeBatchAsync(_cts.Token).PipeTo(Self);
            return;
        }

        _inFlightCount = claimed.Items.Count;
        _batchAckIds.Clear();

        foreach (var item in claimed.Items)
        {
            _batchAckIds.Add(item.Contact.Id);
            _senderPool.Tell(new SendEmail(
                _batch.CampaignId,
                _batch.TenantId,
                item.Contact,
                _metadata!.FromName,
                _metadata.FromEmail,
                _metadata.Subject,
                _parsedTemplate!,
                _links,
                item.JourneyEnrollmentId));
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

        _inFlightCount--;
        if (_inFlightCount > 0)
        {
            return;
        }

        AcknowledgeAndContinueAsync([.. _batchAckIds], _cts.Token).PipeTo(Self);
    }

    private async Task<BatchInitResult> InitializeAsync(CancellationToken ct)
    {
        try
        {
            await _redisRepo.RequeueInFlightContactsAsync(_batch.CacheContactsPendingKey, ct);
            var (html, metadata, links) = await LoadOrHydrateAssetsAsync(ct);

            if (string.IsNullOrWhiteSpace(html) || metadata is null)
            {
                return new BatchInitResult(null, null, [], "JourneyStep campaign template or metadata not found.");
            }

            var parsedTemplate = _templateReplacer.ParseTemplate(html);
            return new BatchInitResult(parsedTemplate, metadata, links ?? []);
        }
        catch (Exception ex)
        {
            return new BatchInitResult(null, null, [], ex.Message);
        }
    }

    private async Task<(string? Html, CachedCampaignMetadata? Metadata, IReadOnlyList<ExtractedLink>? Links)>
        LoadOrHydrateAssetsAsync(CancellationToken ct)
    {
        var html = await _redisRepo.GetHtmlTemplateAsync(_batch.CacheHtmlTemplateKey, ct);
        var metadata = await _redisRepo.GetCampaignMetadataAsync(_batch.CacheMetadataKey, ct);
        var links = await _redisRepo.GetExtractedLinksAsync(_batch.CacheLinksKey, ct);

        if (!string.IsNullOrWhiteSpace(html) && metadata is not null && links is not null)
        {
            return (html, metadata, links);
        }

        await _cacheHydrator.EnsureHydratedAsync(_batch.TenantId, _batch.CampaignId, ct);

        html = await _redisRepo.GetHtmlTemplateAsync(_batch.CacheHtmlTemplateKey, ct);
        metadata = await _redisRepo.GetCampaignMetadataAsync(_batch.CacheMetadataKey, ct);
        links = await _redisRepo.GetExtractedLinksAsync(_batch.CacheLinksKey, ct);

        return (html, metadata, links);
    }

    private async Task<BatchClaimed> ClaimNextBatchAsync(CancellationToken ct)
    {
        try
        {
            var items = await _redisRepo.ClaimNextJourneyBatchAsync(
                _batch.CacheContactsKey,
                _batch.CacheContactsPendingKey,
                _settings.BatchSize,
                ct);
            return new BatchClaimed(items);
        }
        catch (Exception ex)
        {
            return new BatchClaimed([], ex.Message);
        }
    }

    private async Task<BatchClaimed> AcknowledgeAndContinueAsync(
        IReadOnlyCollection<Guid> ackIds,
        CancellationToken ct)
    {
        try
        {
            await _redisRepo.AcknowledgeContactsAsync(_batch.CacheContactsPendingKey, ackIds, ct);
            return await ClaimNextBatchAsync(ct);
        }
        catch (Exception ex)
        {
            return new BatchClaimed([], ex.Message);
        }
    }

    private async Task<BatchFinalized> FinalizeBatchAsync(CancellationToken ct)
    {
        var total = _emailsSent + _emailsFailed;
        await _eventPublisher.PublishJourneyBatchCompletedAsync(
            new JourneyBatchEmailsCompletedEvent(
                _batch.BatchId,
                _batch.JourneyId,
                _batch.CampaignId,
                _batch.TenantId,
                total,
                _emailsSent,
                _emailsFailed,
                DateTime.UtcNow),
            ct);

        // Delete ONLY per-batch keys — preserve shared JourneyStep template/metadata/links keys.
        await _redisRepo.DeleteJourneyBatchCacheAsync(_batch.CacheContactsKey, _batch.CacheContactsPendingKey, ct);
        return BatchFinalized.Instance;
    }
}
