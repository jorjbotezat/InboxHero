namespace InboxHero.Shared.Kafka;

public abstract class BatchKafkaConsumerBase(
    string bootstrapServers,
    string groupId,
    string topicName,
    ILogger logger,
    IProducer<string, string>? dlqProducer = null,
    IConsumer<string, string>? consumer = null) : BackgroundService
{
    private const int MaxBatchSize = 500;
    private static readonly long BatchWindowTicks = (long)(Stopwatch.Frequency * 0.1);

    private readonly string _dlqTopicName = $"{topicName}-dlq";
    private readonly IConsumer<string, string>? _injectedConsumer = consumer;

    public abstract Task ProcessBatchAsync(
        IConsumer<string, string> consumer,
        List<ConsumeResult<string, string>> batch,
        CancellationToken ct);

    protected string TopicName => topicName;

    protected ILogger Logger => logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();

        var kafkaConsumer = CreateConsumer();
        kafkaConsumer.Subscribe(topicName);
        logger.LogInformation("Batch Kafka consumer {GroupId} subscribed to topic {Topic}", groupId, topicName);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var first = await ConsumeFirstAsync(kafkaConsumer, stoppingToken);
                if (first is null)
                {
                    continue;
                }

                var batch = CollectBatch(kafkaConsumer, first, stoppingToken);
                await ExecuteBatchWithErrorHandlingAsync(kafkaConsumer, batch, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful shutdown
        }
        finally
        {
            CloseConsumer(kafkaConsumer);
        }
    }

    protected static void SeekToBatchStart(
        IConsumer<string, string> consumer,
        List<ConsumeResult<string, string>> batch)
    {
        var earliestOffsets = new Dictionary<TopicPartition, Offset>();
        foreach (var cr in batch)
        {
            if (!earliestOffsets.TryGetValue(cr.TopicPartition, out var current) || cr.Offset < current)
            {
                earliestOffsets[cr.TopicPartition] = cr.Offset;
            }
        }

        foreach (var (partition, offset) in earliestOffsets)
        {
            consumer.Seek(new TopicPartitionOffset(partition, offset));
        }
    }

    protected void CommitBatchOffsets(IConsumer<string, string> consumer, List<ConsumeResult<string, string>> batch)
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
            logger.LogWarning(ex, "Failed to commit batch offsets for topic {Topic}", topicName);
        }
    }

    protected async Task PublishToDlqAsync(ConsumeResult<string, string> cr, Exception ex)
    {
        if (dlqProducer is null)
        {
            logger.LogError(ex, "Dropping poison message (no DLQ producer). Partition={Partition} Offset={Offset}",
                cr.Partition, cr.Offset);
            return;
        }

        try
        {
            var dlqHeaders = new Headers
            {
                { "x-original-topic", Encoding.UTF8.GetBytes(topicName) },
                { "x-exception", Encoding.UTF8.GetBytes(ex.Message) }
            };

            await dlqProducer.ProduceAsync(_dlqTopicName, new Message<string, string>
            {
                Key = cr.Message.Key,
                Value = cr.Message.Value,
                Headers = dlqHeaders
            });

            logger.LogWarning(ex, "Published poison message to DLQ topic {DlqTopic}. Partition={Partition} Offset={Offset}",
                _dlqTopicName, cr.Partition, cr.Offset);
        }
        catch (Exception dlqEx)
        {
            logger.LogError(dlqEx, "Failed publishing to DLQ topic {DlqTopic}. Original message dropped. Partition={Partition} Offset={Offset}",
                _dlqTopicName, cr.Partition, cr.Offset);
        }
    }

    private IConsumer<string, string> CreateConsumer()
    {
        return _injectedConsumer ?? new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = bootstrapServers,
            GroupId = groupId,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
            FetchMinBytes = 1,
            BrokerAddressFamily = BrokerAddressFamily.V4
        }).Build();
    }

    private async Task<ConsumeResult<string, string>?> ConsumeFirstAsync(
        IConsumer<string, string> kafkaConsumer,
        CancellationToken stoppingToken)
    {
        try
        {
            var first = kafkaConsumer.Consume(TimeSpan.FromMilliseconds(250));
            return first is null || first.IsPartitionEOF ? null : first;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (ConsumeException ex)
        {
            logger.LogError(ex, "Kafka consume error in {GroupId}: {Reason}", groupId, ex.Error.Reason);
            await Task.Delay(500, stoppingToken);
            return null;
        }
    }

    private static List<ConsumeResult<string, string>> CollectBatch(
        IConsumer<string, string> kafkaConsumer,
        ConsumeResult<string, string> first,
        CancellationToken stoppingToken)
    {
        List<ConsumeResult<string, string>> batch = [with(capacity: MaxBatchSize), first];
        var deadline = Stopwatch.GetTimestamp() + BatchWindowTicks;

        while (batch.Count < MaxBatchSize && Stopwatch.GetTimestamp() < deadline && !stoppingToken.IsCancellationRequested)
        {
            var next = kafkaConsumer.Consume(TimeSpan.FromMilliseconds(5));
            if (next is null || next.IsPartitionEOF)
            {
                break;
            }

            batch.Add(next);
        }

        return batch;
    }

    private async Task ExecuteBatchWithErrorHandlingAsync(
        IConsumer<string, string> kafkaConsumer,
        List<ConsumeResult<string, string>> batch,
        CancellationToken stoppingToken)
    {
        try
        {
            await ProcessBatchAsync(kafkaConsumer, batch, stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(
                ex,
                "Unhandled error processing batch of {Count} messages for topic {Topic}. Seeking back to batch start.",
                batch.Count,
                topicName);
            TrySeekToBatchStart(kafkaConsumer, batch);
            await Task.Delay(1000, stoppingToken);
        }
    }

    private void TrySeekToBatchStart(
        IConsumer<string, string> kafkaConsumer,
        List<ConsumeResult<string, string>> batch)
    {
        try
        {
            SeekToBatchStart(kafkaConsumer, batch);
        }
        catch (KafkaException ex)
        {
            logger.LogWarning(
                ex,
                "Failed to seek batch Kafka consumer {GroupId} back to batch start for topic {Topic}.",
                groupId,
                topicName);
        }
    }

    private void CloseConsumer(IConsumer<string, string> kafkaConsumer)
    {
        try
        {
            kafkaConsumer.Close();
            kafkaConsumer.Dispose();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Error closing batch Kafka consumer {GroupId}.", groupId);
        }
    }
}
