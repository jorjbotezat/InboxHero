namespace InboxHero.EngagementProjectionService.Infrastructure;

public sealed class BatchEngagementProjectionConsumer(
    string bootstrapServers,
    string groupId,
    string topicName,
    ElasticsearchClient esClient,
    ILogger<BatchEngagementProjectionConsumer> logger,
    IProducer<string, string>? dlqProducer = null,
    IConsumer<string, string>? consumer = null)
    : BatchKafkaConsumerBase(bootstrapServers, groupId, topicName, logger, dlqProducer, consumer)
{
    private const int MaxBatchAttempts = 3;

    private const string EngagementUpsertScript = """
        def updates = [
            'sentIds': params.newSent,
            'failedIds': params.newFailed,
            'openerIds': params.newOpeners,
            'clickerIds': params.newClickers
        ];
        for (entry in updates.entrySet()) {
            def field = entry.getKey();
            def additions = entry.getValue();
            if (ctx._source[field] == null) {
                ctx._source[field] = new ArrayList();
            }
            if (additions != null && !additions.isEmpty()) {
                Set existing = new HashSet(ctx._source[field]);
                for (def id : additions) {
                    if (existing.add(id)) {
                        ctx._source[field].add(id);
                    }
                }
            }
        }
        """;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ElasticsearchClient _esClient = esClient;

    public override async Task ProcessBatchAsync(
        IConsumer<string, string> consumer,
        List<ConsumeResult<string, string>> batch,
        CancellationToken ct)
    {
        var events = new List<AnalyticsEventIngested>();
        var sentEvents = new List<EmailSentEvent>();
        var failedEvents = new List<EmailFailedEvent>();
        var validRecords = new List<ConsumeResult<string, string>>();

        foreach (var cr in batch)
        {
            if (await TryDeserializeRecordAsync(cr, events, sentEvents, failedEvents))
            {
                validRecords.Add(cr);
            }
        }

        if (events.Count > 0 || sentEvents.Count > 0 || failedEvents.Count > 0)
        {
            await ProcessEventsWithRetryAsync(events, sentEvents, failedEvents, validRecords, ct);
        }

        CommitBatchOffsets(consumer, batch);
    }

    private async Task<bool> TryDeserializeRecordAsync(
        ConsumeResult<string, string> cr,
        List<AnalyticsEventIngested> events,
        List<EmailSentEvent> sentEvents,
        List<EmailFailedEvent> failedEvents)
    {
        var raw = cr.Message?.Value;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        try
        {
            var envelope = JsonSerializer.Deserialize<OutboxEnvelope>(raw, JsonOptions);
            if (envelope is null || string.IsNullOrWhiteSpace(envelope.Payload))
            {
                return false;
            }

            return TryAddEnvelopeEvent(envelope, events, sentEvents, failedEvents);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to deserialize envelope at partition {Partition} offset {Offset}", cr.Partition, cr.Offset);
            await PublishToDlqAsync(cr, ex);
            return false;
        }
    }

    private static bool TryAddEnvelopeEvent(
        OutboxEnvelope envelope,
        List<AnalyticsEventIngested> events,
        List<EmailSentEvent> sentEvents,
        List<EmailFailedEvent> failedEvents)
    {
        switch (envelope.Type)
        {
            case nameof(AnalyticsEventIngested):
                if (JsonSerializer.Deserialize<AnalyticsEventIngested>(envelope.Payload, JsonOptions) is { } ingested)
                {
                    events.Add(ingested);
                    return true;
                }
                return false;
            case nameof(EmailSentEvent):
                if (JsonSerializer.Deserialize<EmailSentEvent>(envelope.Payload, JsonOptions) is { } sent)
                {
                    sentEvents.Add(sent);
                    return true;
                }
                return false;
            case nameof(EmailFailedEvent):
                if (JsonSerializer.Deserialize<EmailFailedEvent>(envelope.Payload, JsonOptions) is { } failed)
                {
                    failedEvents.Add(failed);
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    private async Task ProcessEventsWithRetryAsync(
        List<AnalyticsEventIngested> events,
        List<EmailSentEvent> sentEvents,
        List<EmailFailedEvent> failedEvents,
        List<ConsumeResult<string, string>> validRecords,
        CancellationToken ct)
    {
        for (var attempt = 1; attempt <= MaxBatchAttempts; attempt++)
        {
            try
            {
                await ProcessEventsAsync(events, sentEvents, failedEvents, ct);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException && attempt < MaxBatchAttempts)
            {
                Logger.LogWarning(
                    ex,
                    "Batch engagement projection attempt {Attempt}/{Max} failed for topic {Topic}. Retrying...",
                    attempt,
                    MaxBatchAttempts,
                    TopicName);
                await Task.Delay(Random.Shared.Next(100, 300), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (validRecords.Count <= 1 || !await TryProcessRecordsIndividuallyAsync(validRecords, ct))
                {
                    Logger.LogError(
                        ex,
                        "Batch engagement projection failed after {Max} attempts for topic {Topic}. Rethrowing for consumer seek.",
                        MaxBatchAttempts,
                        TopicName);
                    throw;
                }

                return;
            }
        }
    }

    private async Task<bool> TryProcessRecordsIndividuallyAsync(
        List<ConsumeResult<string, string>> validRecords,
        CancellationToken ct)
    {
        var succeededCount = 0;
        var failedRecords = new List<(ConsumeResult<string, string> Record, Exception Error)>();

        foreach (var cr in validRecords)
        {
            try
            {
                await ProcessSingleRecordAsync(cr, ct);
                succeededCount++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failedRecords.Add((cr, ex));
            }
        }

        if (succeededCount == 0 && failedRecords.Count > 0)
        {
            return false;
        }

        foreach (var (record, error) in failedRecords)
        {
            Logger.LogError(
                error,
                "Single-record engagement projection failed for Partition={Partition} Offset={Offset}. Routing to DLQ.",
                record.Partition,
                record.Offset);
            await PublishToDlqAsync(record, error);
        }

        return true;
    }

    private async Task ProcessSingleRecordAsync(ConsumeResult<string, string> cr, CancellationToken ct)
    {
        var events = new List<AnalyticsEventIngested>();
        var sentEvents = new List<EmailSentEvent>();
        var failedEvents = new List<EmailFailedEvent>();

        if (!await TryDeserializeRecordAsync(cr, events, sentEvents, failedEvents))
        {
            return;
        }

        await ProcessEventsAsync(events, sentEvents, failedEvents, ct);
    }

    private async Task ProcessEventsAsync(
        List<AnalyticsEventIngested> events,
        List<EmailSentEvent> sentEvents,
        List<EmailFailedEvent> failedEvents,
        CancellationToken ct)
    {
        await IndexLinkClicksAsync(events, ct);
        await UpdateOpenedInteractionsAsync(events, ct);
        await UpdateCampaignEngagementsAsync(events, sentEvents, failedEvents, ct);
        await UpdateLinkEngagementsAsync(events, ct);
    }

    private async Task IndexLinkClicksAsync(List<AnalyticsEventIngested> events, CancellationToken ct)
    {
        var linkClicks = events
            .Where(e => e.EventType == AnalyticsEventType.LinkClicked)
            .Select(e => new ContactLinkClickDocument(
                e.TenantId,
                e.ContactId,
                e.CampaignId,
                e.LinkId,
                e.Url,
                e.Timestamp))
            .ToList();

        if (linkClicks.Count == 0)
        {
            return;
        }

        var bulkResponse = await _esClient.BulkAsync(b => b
            .Index(ResourceNames.ElasticsearchIndex.ContactLinkClicks)
            .IndexMany(linkClicks), ct);

        if (bulkResponse is null || !bulkResponse.IsValidResponse || bulkResponse.Errors)
        {
            throw new InvalidOperationException(
                $"Failed bulk indexing contact link clicks: {SummarizeBulkErrors(bulkResponse)}");
        }
    }

    private static string SummarizeBulkErrors(BulkResponse? bulkResponse)
    {
        if (bulkResponse is null)
        {
            return "Elasticsearch returned a null bulk response.";
        }

        var itemErrors = bulkResponse.ItemsWithErrors
            ?.Take(5)
            .Select(item => $"{item.Operation}({item.Id}): {item.Status} {item.Error?.Reason}")
            .ToList();

        if (itemErrors is { Count: > 0 })
        {
            return $"{bulkResponse.DebugInformation}; ItemsWithErrors: {string.Join("; ", itemErrors)}";
        }

        return bulkResponse.DebugInformation ?? "Invalid Elasticsearch bulk response.";
    }

    private async Task UpdateOpenedInteractionsAsync(List<AnalyticsEventIngested> events, CancellationToken ct)
    {
        var openedInteractions = events
            .Where(e => e.EventType == AnalyticsEventType.EmailOpened)
            .GroupBy(e => (e.TenantId, e.ContactId, e.CampaignId))
            .Select(g => new OpenedInteractionUpdate(
                g.Key.TenantId,
                g.Key.ContactId,
                g.Key.CampaignId,
                g.Count(),
                g.Max(x => x.Timestamp)))
            .ToList();

        if (openedInteractions.Count == 0)
        {
            return;
        }

        await Parallel.ForEachAsync(
            openedInteractions,
            new ParallelOptions { MaxDegreeOfParallelism = 16, CancellationToken = ct },
            UpdateSingleOpenedInteractionAsync);
    }

    private async ValueTask UpdateSingleOpenedInteractionAsync(OpenedInteractionUpdate item, CancellationToken token)
    {
        var docId = $"{item.TenantId:N}:{item.ContactId:N}:{item.CampaignId:N}";
        var updateResponse = await _esClient.UpdateAsync<object, object>(
            ResourceNames.ElasticsearchIndex.ContactCampaignInteractions,
            docId,
            u => u
                .RetryOnConflict(3)
                .Script(s => s
                    .Source("ctx._source.openCount += params.addedOpens; ctx._source.lastOpenedAt = params.lastOpenedAt;")
                    .Params(p => p
                        .Add("addedOpens", item.AddedOpens)
                        .Add("lastOpenedAt", item.MaxOpenedAt))
                )
                .Upsert(new
                {
                    tenantId = item.TenantId,
                    contactId = item.ContactId,
                    campaignId = item.CampaignId,
                    openCount = item.AddedOpens,
                    lastOpenedAt = item.MaxOpenedAt
                }),
            token);

        if (updateResponse is null || !updateResponse.IsValidResponse)
        {
            throw new InvalidOperationException(
                $"Failed updating contact interaction {docId}: {updateResponse?.DebugInformation ?? "null response"}");
        }
    }

    private Task UpdateCampaignEngagementsAsync(
        List<AnalyticsEventIngested> events,
        List<EmailSentEvent> sentEvents,
        List<EmailFailedEvent> failedEvents,
        CancellationToken ct)
    {
        var campaignIds = events.Select(e => e.CampaignId)
            .Concat(sentEvents.Select(e => e.CampaignId))
            .Concat(failedEvents.Select(e => e.CampaignId))
            .Distinct();

        var campaignTasks = campaignIds.Select(campaignId =>
        {
            var newSent = sentEvents
                .Where(e => e.CampaignId == campaignId)
                .Select(e => e.ContactId.ToString("D"))
                .Distinct()
                .ToList();

            var newFailed = failedEvents
                .Where(e => e.CampaignId == campaignId)
                .Select(e => e.ContactId.ToString("D"))
                .Distinct()
                .ToList();

            var newOpeners = events
                .Where(e => e.CampaignId == campaignId && e.EventType == AnalyticsEventType.EmailOpened)
                .Select(e => e.ContactId.ToString("D"))
                .Distinct()
                .ToList();

            var newClickers = events
                .Where(e => e.CampaignId == campaignId && e.EventType == AnalyticsEventType.LinkClicked)
                .Select(e => e.ContactId.ToString("D"))
                .Distinct()
                .ToList();

            if (newSent.Count == 0 && newFailed.Count == 0 && newOpeners.Count == 0 && newClickers.Count == 0)
            {
                return Task.CompletedTask;
            }

            return UpdateEngagementDocumentAsync(
                campaignId.ToString("N"),
                newSent,
                newFailed,
                newOpeners,
                newClickers,
                ct);
        });

        return Task.WhenAll(campaignTasks);
    }

    private Task UpdateLinkEngagementsAsync(List<AnalyticsEventIngested> events, CancellationToken ct)
    {
        var linkTasks = events
            .Where(e => e.EventType == AnalyticsEventType.LinkClicked && e.LinkId.HasValue)
            .GroupBy(e => (e.CampaignId, LinkId: e.LinkId!.Value))
            .Select(group =>
            {
                var newClickers = group
                    .Select(e => e.ContactId.ToString("D"))
                    .Distinct()
                    .ToList();

                var docId = $"{group.Key.CampaignId:N}:{group.Key.LinkId:N}";
                return UpdateEngagementDocumentAsync(docId, [], [], [], newClickers, ct);
            });

        return Task.WhenAll(linkTasks);
    }

    private async Task UpdateEngagementDocumentAsync(
        string docId,
        List<string> newSent,
        List<string> newFailed,
        List<string> newOpeners,
        List<string> newClickers,
        CancellationToken ct)
    {
        var updateResponse = await _esClient.UpdateAsync<object, object>(
            ResourceNames.ElasticsearchIndex.CampaignEngagements,
            docId,
            u => u
                .RetryOnConflict(5)
                .Script(s => s
                    .Source(EngagementUpsertScript)
                    .Params(p => p
                        .Add("newSent", newSent)
                        .Add("newFailed", newFailed)
                        .Add("newOpeners", newOpeners)
                        .Add("newClickers", newClickers))
                )
                .Upsert(new Dictionary<string, object>
                {
                    { "sentIds", newSent },
                    { "failedIds", newFailed },
                    { "openerIds", newOpeners },
                    { "clickerIds", newClickers }
                }),
            ct);

        if (updateResponse is null || !updateResponse.IsValidResponse)
        {
            throw new InvalidOperationException(
                $"Failed updating campaign engagement {docId}: {updateResponse?.DebugInformation ?? "null response"}");
        }
    }

    private sealed record OpenedInteractionUpdate(
        Guid TenantId,
        Guid ContactId,
        Guid CampaignId,
        int AddedOpens,
        DateTimeOffset MaxOpenedAt);

    private sealed record ContactLinkClickDocument(
        Guid tenantId,
        Guid contactId,
        Guid campaignId,
        Guid? linkId,
        string? url,
        DateTimeOffset timestamp);
}
