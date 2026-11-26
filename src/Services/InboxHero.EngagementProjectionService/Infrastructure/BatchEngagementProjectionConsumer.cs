using System.Diagnostics;
using System.Text;
using Confluent.Kafka;
using Elastic.Clients.Elasticsearch;
using InboxHero.Shared.Contracts.Messaging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InboxHero.EngagementProjectionService.Infrastructure;

public sealed class BatchEngagementProjectionConsumer(
    string bootstrapServers,
    string groupId,
    string topicName,
    ElasticsearchClient esClient,
    ILogger<BatchEngagementProjectionConsumer> logger,
    IProducer<string, string>? dlqProducer = null,
    IConsumer<string, string>? consumer = null) : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string _bootstrapServers = bootstrapServers;
    private readonly string _groupId = groupId;
    private readonly string _topicName = topicName;
    private readonly string _dlqTopicName = $"{topicName}-dlq";
    private readonly ElasticsearchClient _esClient = esClient;
    private readonly ILogger<BatchEngagementProjectionConsumer> _logger = logger;
    private readonly IProducer<string, string>? _dlqProducer = dlqProducer;
    private readonly IConsumer<string, string>? _injectedConsumer = consumer;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();

        var kafkaConsumer = _injectedConsumer ?? new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = _bootstrapServers,
            GroupId = _groupId,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
            FetchMinBytes = 1,
            BrokerAddressFamily = BrokerAddressFamily.V4
        }).Build();

        kafkaConsumer.Subscribe(_topicName);
        _logger.LogInformation("Batch Kafka consumer {GroupId} subscribed to topic {Topic}", _groupId, _topicName);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                ConsumeResult<string, string>? first = null;
                try
                {
                    first = kafkaConsumer.Consume(TimeSpan.FromMilliseconds(250));
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (ConsumeException ex)
                {
                    _logger.LogError(ex, "Kafka consume error in {GroupId}: {Reason}", _groupId, ex.Error.Reason);
                    await Task.Delay(500, stoppingToken);
                    continue;
                }

                if (first is null || first.IsPartitionEOF)
                {
                    continue;
                }

                List<ConsumeResult<string, string>> batch = [with(capacity: 500), first];
                var deadline = Stopwatch.GetTimestamp() + (long)(Stopwatch.Frequency * 0.1); // 100ms window
                while (batch.Count < 500 && Stopwatch.GetTimestamp() < deadline && !stoppingToken.IsCancellationRequested)
                {
                    var next = kafkaConsumer.Consume(TimeSpan.FromMilliseconds(5));
                    if (next is null || next.IsPartitionEOF)
                    {
                        break;
                    }
                    batch.Add(next);
                }

                await ProcessBatchAsync(kafkaConsumer, batch, stoppingToken);
            }
        }
        finally
        {
            try
            {
                kafkaConsumer.Close();
                kafkaConsumer.Dispose();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error closing batch Kafka consumer {GroupId}.", _groupId);
            }
        }
    }

    public async Task ProcessBatchAsync(
        IConsumer<string, string> consumer,
        List<ConsumeResult<string, string>> batch,
        CancellationToken ct)
    {
        var events = new List<AnalyticsEventIngested>();
        var sentEvents = new List<EmailSentEvent>();
        var failedEvents = new List<EmailFailedEvent>();

        foreach (var cr in batch)
        {
            await TryDeserializeRecordAsync(cr, events, sentEvents, failedEvents);
        }

        if (events.Count > 0 || sentEvents.Count > 0 || failedEvents.Count > 0)
        {
            await ProcessEventsAsync(events, sentEvents, failedEvents, ct);
        }

        CommitBatchOffsets(consumer, batch);
    }

    private async Task TryDeserializeRecordAsync(
        ConsumeResult<string, string> cr,
        List<AnalyticsEventIngested> events,
        List<EmailSentEvent> sentEvents,
        List<EmailFailedEvent> failedEvents)
    {
        var raw = cr.Message?.Value;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        try
        {
            var envelope = JsonSerializer.Deserialize<OutboxEnvelope>(raw, JsonOptions);
            if (envelope is null || string.IsNullOrWhiteSpace(envelope.Payload))
            {
                return;
            }

            switch (envelope.Type)
            {
                case nameof(AnalyticsEventIngested):
                    if (JsonSerializer.Deserialize<AnalyticsEventIngested>(envelope.Payload, JsonOptions) is { } ingested)
                    {
                        events.Add(ingested);
                    }
                    break;
                case nameof(EmailSentEvent):
                    if (JsonSerializer.Deserialize<EmailSentEvent>(envelope.Payload, JsonOptions) is { } sent)
                    {
                        sentEvents.Add(sent);
                    }
                    break;
                case nameof(EmailFailedEvent):
                    if (JsonSerializer.Deserialize<EmailFailedEvent>(envelope.Payload, JsonOptions) is { } failed)
                    {
                        failedEvents.Add(failed);
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to deserialize envelope at partition {Partition} offset {Offset}", cr.Partition, cr.Offset);
            await PublishToDlqAsync(cr, ex);
        }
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

        if (bulkResponse is not null && !bulkResponse.IsValidResponse)
        {
            _logger.LogError("Failed bulk indexing contact link clicks: {Error}", bulkResponse.DebugInformation);
        }
    }

    private async Task UpdateOpenedInteractionsAsync(List<AnalyticsEventIngested> events, CancellationToken ct)
    {
        var openedInteractions = events
            .Where(e => e.EventType == AnalyticsEventType.EmailOpened)
            .GroupBy(e => (e.TenantId, e.ContactId, e.CampaignId))
            .Select(g => new
            {
                g.Key.TenantId,
                g.Key.ContactId,
                g.Key.CampaignId,
                AddedOpens = g.Count(),
                MaxOpenedAt = g.Max(x => x.Timestamp)
            })
            .ToList();

        if (openedInteractions.Count == 0)
        {
            return;
        }

        await Parallel.ForEachAsync(
            openedInteractions,
            new ParallelOptions { MaxDegreeOfParallelism = 16, CancellationToken = ct },
            async (item, token) =>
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

                if (updateResponse is not null && !updateResponse.IsValidResponse)
                {
                    _logger.LogError("Failed updating contact interaction {DocId}: {Error}", docId, updateResponse.DebugInformation);
                }
            });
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
                    .Source("""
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
                        """)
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

        if (updateResponse is not null && !updateResponse.IsValidResponse)
        {
            _logger.LogError("Failed updating campaign engagement {DocId}: {Error}", docId, updateResponse.DebugInformation);
        }
    }

    private void CommitBatchOffsets(IConsumer<string, string> consumer, List<ConsumeResult<string, string>> batch)
    {
        var latestOffsets = new Dictionary<TopicPartition, Offset>();
        foreach (var cr in batch)
        {
            var nextOffset = cr.Offset + 1;
            if (!latestOffsets.TryGetValue(cr.TopicPartition, out var current) || nextOffset > current)
            {
                latestOffsets[cr.TopicPartition] = nextOffset;
            }
        }

        var tpos = latestOffsets.Select(kv => new TopicPartitionOffset(kv.Key, kv.Value)).ToList();
        try
        {
            consumer.Commit(tpos);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to commit batch offsets for topic {Topic}", _topicName);
        }
    }

    private async Task PublishToDlqAsync(ConsumeResult<string, string> cr, Exception ex)
    {
        if (_dlqProducer is null)
        {
            _logger.LogError(ex, "Dropping poison message (no DLQ producer). Partition={Partition} Offset={Offset}",
                cr.Partition, cr.Offset);
            return;
        }

        try
        {
            var dlqHeaders = new Headers
            {
                { "x-original-topic", Encoding.UTF8.GetBytes(_topicName) },
                { "x-exception", Encoding.UTF8.GetBytes(ex.Message) }
            };

            await _dlqProducer.ProduceAsync(_dlqTopicName, new Message<string, string>
            {
                Key = cr.Message.Key,
                Value = cr.Message.Value,
                Headers = dlqHeaders
            });

            _logger.LogWarning(ex, "Published poison message to DLQ topic {DlqTopic}. Partition={Partition} Offset={Offset}",
                _dlqTopicName, cr.Partition, cr.Offset);
        }
        catch (Exception dlqEx)
        {
            _logger.LogError(dlqEx, "Failed publishing to DLQ topic {DlqTopic}. Original message dropped. Partition={Partition} Offset={Offset}",
                _dlqTopicName, cr.Partition, cr.Offset);
        }
    }

    public sealed record ContactLinkClickDocument(
        Guid tenantId,
        Guid contactId,
        Guid campaignId,
        Guid? linkId,
        string? url,
        DateTimeOffset timestamp);
}
