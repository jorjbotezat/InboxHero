using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Text;
using Confluent.Kafka;
using InboxHero.AnalyticsService.Infrastructure.AI;
using InboxHero.Shared.Contracts.Messaging;

namespace InboxHero.AnalyticsService.Infrastructure;

public sealed class BatchAnalyticsEventsConsumer(
    string bootstrapServers,
    string groupId,
    string topicName,
    IServiceScopeFactory scopeFactory,
    ILogger<BatchAnalyticsEventsConsumer> logger,
    IProducer<string, string>? dlqProducer = null,
    IConsumer<string, string>? consumer = null,
    ICampaignMetricsBroadcaster? broadcaster = null,
    ICampaignExecutiveSummaryQueue? summaryQueue = null) : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string _bootstrapServers = bootstrapServers;
    private readonly string _groupId = groupId;
    private readonly string _topicName = topicName;
    private readonly string _dlqTopicName = $"{topicName}-dlq";
    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
    private readonly ILogger<BatchAnalyticsEventsConsumer> _logger = logger;
    private readonly IProducer<string, string>? _dlqProducer = dlqProducer;
    private readonly IConsumer<string, string>? _injectedConsumer = consumer;
    private readonly ICampaignMetricsBroadcaster? _broadcaster = broadcaster;
    private readonly ICampaignExecutiveSummaryQueue? _summaryQueue = summaryQueue;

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
        var rows = new Dictionary<string, AnalyticsRow>();
        var completedCampaigns = new HashSet<(Guid TenantId, Guid CampaignId)>();

        foreach (var cr in batch)
        {
            var row = TryExtractRow(cr, completedCampaigns);
            if (row is not null)
            {
                rows[row.Id] = row; // Deduplicate by Id within batch
            }
        }

        if (rows.Count > 0)
        {
            await ExecuteBatchInsertWithRetryAsync(rows.Values, batch, ct);
        }

        CommitBatchOffsets(consumer, batch);

        if (_broadcaster is not null)
        {
            var updatedCampaigns = rows.Values
                .Select(r => (r.TenantId, r.CampaignId))
                .Distinct();

            foreach (var (tenantId, campaignId) in updatedCampaigns)
            {
                var isCompleted = completedCampaigns.Contains((tenantId, campaignId));
                _broadcaster.MarkDirty(tenantId, campaignId, isCompleted);
            }

            foreach (var (tenantId, campaignId) in completedCampaigns)
            {
                _broadcaster.MarkDirty(tenantId, campaignId, isCompleted: true);
            }
        }

        if (_summaryQueue is not null)
        {
            foreach (var (tenantId, campaignId) in completedCampaigns)
            {
                _summaryQueue.TryEnqueue(tenantId, campaignId);
            }
        }
    }

    private AnalyticsRow? TryExtractRow(
        ConsumeResult<string, string> cr,
        HashSet<(Guid TenantId, Guid CampaignId)>? completedCampaigns = null)
    {
        var raw = cr.Message?.Value;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        try
        {
            var envelope = JsonSerializer.Deserialize<OutboxEnvelope>(raw, JsonOptions);
            if (envelope is null || string.IsNullOrWhiteSpace(envelope.Type) || string.IsNullOrWhiteSpace(envelope.Payload))
            {
                return null;
            }

            switch (envelope.Type)
            {
                case nameof(EmailSentEvent):
                {
                    var sent = JsonSerializer.Deserialize<EmailSentEvent>(envelope.Payload, JsonOptions);
                    if (sent is not null)
                    {
                        return new AnalyticsRow(
                            $"{sent.CampaignId}-{sent.ContactId}-EmailSent",
                            "EmailSent",
                            sent.CampaignId,
                            sent.ContactId,
                            sent.TenantId,
                            new DateTimeOffset(sent.SentAt, TimeSpan.Zero),
                            null, null, null, null);
                    }
                    break;
                }

                case nameof(EmailFailedEvent):
                {
                    var failed = JsonSerializer.Deserialize<EmailFailedEvent>(envelope.Payload, JsonOptions);
                    if (failed is not null)
                    {
                        return new AnalyticsRow(
                            $"{failed.CampaignId}-{failed.ContactId}-EmailFailed",
                            "EmailFailed",
                            failed.CampaignId,
                            failed.ContactId,
                            failed.TenantId,
                            new DateTimeOffset(failed.FailedAt, TimeSpan.Zero),
                            null, null, null, null);
                    }
                    break;
                }

                case nameof(AnalyticsEventIngested):
                {
                    var ingested = JsonSerializer.Deserialize<AnalyticsEventIngested>(envelope.Payload, JsonOptions);
                    if (ingested is not null && !string.IsNullOrWhiteSpace(ingested.Id))
                    {
                        return new AnalyticsRow(
                            ingested.Id,
                            ingested.EventType.ToString(),
                            ingested.CampaignId,
                            ingested.ContactId,
                            ingested.TenantId,
                            ingested.Timestamp,
                            ingested.LinkId,
                            ingested.Url,
                            ingested.UserAgent,
                            ingested.IpHash);
                    }
                    break;
                }

                case nameof(CampaignEmailsCompletedEvent):
                {
                    var completed = JsonSerializer.Deserialize<CampaignEmailsCompletedEvent>(envelope.Payload, JsonOptions);
                    if (completed is not null && completedCampaigns is not null)
                    {
                        completedCampaigns.Add((completed.TenantId, completed.CampaignId));
                    }
                    break;
                }

                default:
                    _logger.LogDebug("Ignoring event type {Type} in topic {Topic}", envelope.Type, _topicName);
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to deserialize event at partition {Partition} offset {Offset}", cr.Partition, cr.Offset);
            return null;
        }

        return null;
    }

    private async Task ExecuteBatchInsertWithRetryAsync(
        IReadOnlyCollection<AnalyticsRow> rows,
        List<ConsumeResult<string, string>> batch,
        CancellationToken ct)
    {
        const int maxAttempts = 3;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();
                await InsertRowsAsync(dbContext, rows, ct);
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts)
            {
                _logger.LogWarning(ex, "Batch insert attempt {Attempt}/{Max} failed for topic {Topic}. Retrying...",
                    attempt, maxAttempts, _topicName);
                await Task.Delay(Random.Shared.Next(200, 500), ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Batch insert failed after {Max} attempts for topic {Topic}. Falling back to single-row processing.",
                    maxAttempts, _topicName);
                await ProcessRowsIndividuallyFallbackAsync(batch, ct);
                return;
            }
        }
    }

    private async Task ProcessRowsIndividuallyFallbackAsync(
        List<ConsumeResult<string, string>> batch,
        CancellationToken ct)
    {
        foreach (var cr in batch)
        {
            try
            {
                var row = TryExtractRow(cr);
                if (row is not null)
                {
                    await using var scope = _scopeFactory.CreateAsyncScope();
                    var dbContext = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();
                    await InsertRowsAsync(dbContext, [row], ct);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Single-row fallback failed for message Partition={Partition} Offset={Offset}. Sending to DLQ.",
                    cr.Partition, cr.Offset);
                await PublishToDlqAsync(cr, ex);
            }
        }
    }

    private static async Task InsertRowsAsync(
        AnalyticsDbContext dbContext,
        IReadOnlyCollection<AnalyticsRow> rows,
        CancellationToken ct)
    {
        if (rows.Count == 0) return;

        if (!dbContext.Database.IsRelational())
        {
            foreach (var row in rows)
            {
                if (!await dbContext.AnalyticsEvents.AnyAsync(e => e.Id == row.Id, ct))
                {
                    dbContext.AnalyticsEvents.Add(new AnalyticsEvent
                    {
                        Id = row.Id,
                        EventType = Enum.Parse<AnalyticsEventType>(row.EventType),
                        CampaignId = row.CampaignId,
                        ContactId = row.ContactId,
                        TenantId = row.TenantId,
                        Timestamp = row.Timestamp,
                        LinkId = row.LinkId,
                        Url = row.Url,
                        UserAgent = row.UserAgent,
                        IpHash = row.IpHash
                    });
                }
            }
            await dbContext.SaveChangesAsync(ct);
            return;
        }

        await dbContext.Database.OpenConnectionAsync(ct);
        try
        {
            var conn = dbContext.Database.GetDbConnection();
            await using var cmd = conn.CreateCommand();
            var sb = new StringBuilder();
            sb.Append("""
                INSERT INTO "AnalyticsEvents"
                    ("Id", "EventType", "CampaignId", "ContactId", "TenantId", "Timestamp", "LinkId", "Url", "UserAgent", "IpHash")
                VALUES 
                """);

            var paramIndex = 0;
            var firstRow = true;
            foreach (var row in rows)
            {
                if (!firstRow) sb.Append(", ");
                firstRow = false;

                sb.Append($"(@p{paramIndex}, @p{paramIndex + 1}, @p{paramIndex + 2}, @p{paramIndex + 3}, @p{paramIndex + 4}, @p{paramIndex + 5}, @p{paramIndex + 6}, @p{paramIndex + 7}, @p{paramIndex + 8}, @p{paramIndex + 9})");

                AddParam(cmd, $"@p{paramIndex}", row.Id);
                AddParam(cmd, $"@p{paramIndex + 1}", row.EventType);
                AddParam(cmd, $"@p{paramIndex + 2}", row.CampaignId);
                AddParam(cmd, $"@p{paramIndex + 3}", row.ContactId);
                AddParam(cmd, $"@p{paramIndex + 4}", row.TenantId);
                AddParam(cmd, $"@p{paramIndex + 5}", row.Timestamp);
                AddParam(cmd, $"@p{paramIndex + 6}", (object?)row.LinkId ?? DBNull.Value);
                AddParam(cmd, $"@p{paramIndex + 7}", (object?)row.Url ?? DBNull.Value);
                AddParam(cmd, $"@p{paramIndex + 8}", (object?)row.UserAgent ?? DBNull.Value);
                AddParam(cmd, $"@p{paramIndex + 9}", (object?)row.IpHash ?? DBNull.Value);

                paramIndex += 10;
            }

            sb.Append(" ON CONFLICT (\"Id\") DO NOTHING;");
            cmd.CommandText = sb.ToString();
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            await dbContext.Database.CloseConnectionAsync();
        }
    }

    private static void AddParam(DbCommand cmd, string name, object? value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(p);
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

    public sealed record AnalyticsRow(
        string Id,
        string EventType,
        Guid CampaignId,
        Guid ContactId,
        Guid TenantId,
        DateTimeOffset Timestamp,
        Guid? LinkId,
        string? Url,
        string? UserAgent,
        string? IpHash);
}
