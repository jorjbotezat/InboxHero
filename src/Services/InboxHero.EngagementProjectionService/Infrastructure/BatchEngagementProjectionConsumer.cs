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
            FetchMinBytes = 1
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

        foreach (var cr in batch)
        {
            var raw = cr.Message?.Value;
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            try
            {
                var envelope = JsonSerializer.Deserialize<OutboxEnvelope>(raw, JsonOptions);
                if (envelope is null || string.IsNullOrWhiteSpace(envelope.Payload))
                {
                    continue;
                }

                if (envelope.Type == nameof(AnalyticsEventIngested))
                {
                    var ingested = JsonSerializer.Deserialize<AnalyticsEventIngested>(envelope.Payload, JsonOptions);
                    if (ingested is not null)
                    {
                        events.Add(ingested);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to deserialize envelope at partition {Partition} offset {Offset}", cr.Partition, cr.Offset);
                await PublishToDlqAsync(cr, ex);
            }
        }

        if (events.Count > 0)
        {
            await ProcessEventsAsync(events, ct);
        }

        CommitBatchOffsets(consumer, batch);
    }

    private async Task ProcessEventsAsync(List<AnalyticsEventIngested> events, CancellationToken ct)
    {
        // 1. Link Clicks (ContactLinkClicks)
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

        if (linkClicks.Count > 0)
        {
            var bulkResponse = await _esClient.BulkAsync(b => b
                .Index(ResourceNames.ElasticsearchIndex.ContactLinkClicks)
                .IndexMany(linkClicks), ct);

            if (bulkResponse is not null && !bulkResponse.IsValidResponse)
            {
                _logger.LogError("Failed bulk indexing contact link clicks: {Error}", bulkResponse.DebugInformation);
            }
        }

        // 2. Contact Campaign Interactions (ContactCampaignInteractions)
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

        if (openedInteractions.Count > 0)
        {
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

        // 3. Campaign Engagement Lists (CampaignEngagements)
        var campaignIds = events.Select(e => e.CampaignId).Distinct();

        var campaignTasks = campaignIds.Select(async campaignId =>
        {
            var newOpeners = events
                .Where(e => e.CampaignId == campaignId && e.EventType == AnalyticsEventType.EmailOpened)
                .Select(e => e.ContactId.ToString("N"))
                .Distinct()
                .ToList();

            var newClickers = events
                .Where(e => e.CampaignId == campaignId && e.EventType == AnalyticsEventType.LinkClicked)
                .Select(e => e.ContactId.ToString("N"))
                .Distinct()
                .ToList();

            if (newOpeners.Count == 0 && newClickers.Count == 0)
            {
                return;
            }

            var docId = campaignId.ToString("N");
            var updateResponse = await _esClient.UpdateAsync<object, object>(
                ResourceNames.ElasticsearchIndex.CampaignEngagements,
                docId,
                u => u
                    .RetryOnConflict(5)
                    .Script(s => s
                        .Source("""
                            if (ctx._source.openerIds == null) {
                                ctx._source.openerIds = new ArrayList();
                            }
                            if (ctx._source.clickerIds == null) {
                                ctx._source.clickerIds = new ArrayList();
                            }
                            if (params.newOpeners != null && !params.newOpeners.isEmpty()) {
                                Set openSet = new HashSet(ctx._source.openerIds);
                                for (def id : params.newOpeners) {
                                    if (openSet.add(id)) {
                                        ctx._source.openerIds.add(id);
                                    }
                                }
                            }
                            if (params.newClickers != null && !params.newClickers.isEmpty()) {
                                Set clickSet = new HashSet(ctx._source.clickerIds);
                                for (def id : params.newClickers) {
                                    if (clickSet.add(id)) {
                                        ctx._source.clickerIds.add(id);
                                    }
                                }
                            }
                            """)
                        .Params(p => p
                            .Add("newOpeners", newOpeners)
                            .Add("newClickers", newClickers))
                    )
                    .Upsert(new Dictionary<string, object>
                    {
                        { "openerIds", newOpeners },
                        { "clickerIds", newClickers }
                    }),
                ct);

            if (updateResponse is not null && !updateResponse.IsValidResponse)
            {
                _logger.LogError("Failed updating campaign engagement {DocId}: {Error}", docId, updateResponse.DebugInformation);
            }
        });

        await Task.WhenAll(campaignTasks);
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
