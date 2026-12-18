namespace InboxHero.Shared.Kafka;

public sealed class KafkaEventsHandler(
    ILogger<KafkaEventsHandler> logger,
    IConsumer<string, string> consumer,
    IServiceProvider serviceProvider,
    OutboxEventTypeResolver eventTypeResolver,
    string topicName,
    IProducer<string, string>? dlqProducer = null) : BackgroundService
{
    private readonly string _topicName = string.IsNullOrWhiteSpace(topicName)
        ? throw new ArgumentException("Topic name must be provided.", nameof(topicName))
        : topicName;

    private readonly string _dlqTopicName = $"{topicName}-dlq";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const int MaxAttempts = 5;

    private readonly IdempotencyStore _idempotency = new();
    private readonly ConcurrentDictionary<string, int> _attemptCounts = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();

        consumer.Subscribe(_topicName);
        logger.LogInformation("Kafka consumer subscribed to topic {Topic}", _topicName);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                if (!await ConsumeNextMessageAsync(stoppingToken))
                {
                    break;
                }
            }
        }
        finally
        {
            CloseConsumerSafely();
        }
    }

    private async Task<bool> ConsumeNextMessageAsync(CancellationToken stoppingToken)
    {
        ConsumeResult<string, string>? cr = null;
        try
        {
            cr = consumer.Consume(stoppingToken);
            if (cr is not null && !cr.IsPartitionEOF)
            {
                await HandleMessageAsync(cr, stoppingToken);
            }

            return true;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return false;
        }
        catch (ConsumeException ex)
        {
            logger.LogError(ex, "Kafka consume error: {Reason}", ex.Error.Reason);
            await Task.Delay(500, stoppingToken);
            return true;
        }
        catch (Exception ex)
        {
            LogUnhandledConsumeError(cr, ex);
            await Task.Delay(RandomJitter(1000, 2500), stoppingToken);
            return true;
        }
    }

    private void LogUnhandledConsumeError(ConsumeResult<string, string>? cr, Exception ex)
    {
        if (cr is not null)
        {
            logger.LogError(ex, "Unhandled error processing message Partition={Partition} Offset={Offset}", cr.Partition, cr.Offset);
            return;
        }

        logger.LogError(ex, "Unhandled error in consumer loop");
    }

    private void CloseConsumerSafely()
    {
        try
        {
            consumer.Close();
            consumer.Dispose();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Error closing Kafka consumer.");
        }
    }

    private async Task HandleMessageAsync(ConsumeResult<string, string> cr, CancellationToken ct)
    {
        var raw = cr.Message.Value;
        var messageKey = GetMessageKey(cr);
        if (string.IsNullOrWhiteSpace(raw))
        {
            CommitAndClearAttempts(cr, messageKey);
            return;
        }

        try
        {
            await ProcessEnvelopeAsync(cr, raw, messageKey, ct);
        }
        catch (Exception ex)
        {
            await HandleProcessingFailureAsync(cr, messageKey, ex, ct);
        }
    }

    private async Task ProcessEnvelopeAsync(
        ConsumeResult<string, string> cr,
        string raw,
        string messageKey,
        CancellationToken ct)
    {
        var envelope = JsonSerializer.Deserialize<OutboxEnvelope>(raw, JsonOptions)
            ?? throw new InvalidOperationException("Envelope deserialized null.");

        if (!TryResolveDomainEvent(cr, envelope, out var domainEvent))
        {
            CommitAndClearAttempts(cr, messageKey);
            return;
        }

        // Create a scope to resolve scoped services like IMediator and its handlers
        await using var scope = serviceProvider.CreateAsyncScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        await mediator.Send(domainEvent!, ct);

        _idempotency.MarkProcessed(envelope.Id);
        CommitAndClearAttempts(cr, messageKey);
    }

    private bool TryResolveDomainEvent(
        ConsumeResult<string, string> cr,
        OutboxEnvelope envelope,
        out object? domainEvent)
    {
        domainEvent = null;

        if (string.IsNullOrWhiteSpace(envelope.Type) || string.IsNullOrWhiteSpace(envelope.Payload))
        {
            logger.LogWarning("Discarding malformed envelope Partition={Partition} Offset={Offset}", cr.Partition, cr.Offset);
            return false;
        }

        if (!eventTypeResolver.TryResolve(envelope.Type, out var eventType) || eventType is null)
        {
            logger.LogDebug("Skipping unregistered event type {Type}. Partition={Partition} Offset={Offset}", envelope.Type, cr.Partition, cr.Offset);
            return false;
        }

        // Idempotency guard: skip messages already processed by this instance.
        if (_idempotency.HasBeenProcessed(envelope.Id))
        {
            logger.LogDebug("Skipping duplicate message (id={Id}). Partition={Partition} Offset={Offset}", envelope.Id, cr.Partition, cr.Offset);
            return false;
        }

        domainEvent = JsonSerializer.Deserialize(envelope.Payload, eventType, JsonOptions);
        if (domainEvent is null)
        {
            logger.LogWarning("Payload deserialization returned null for {Type}. Partition={Partition} Offset={Offset}", envelope.Type, cr.Partition, cr.Offset);
            return false;
        }

        return true;
    }

    private async Task HandleProcessingFailureAsync(
        ConsumeResult<string, string> cr,
        string messageKey,
        Exception ex,
        CancellationToken ct)
    {
        var attempts = _attemptCounts.AddOrUpdate(messageKey, 1, static (_, current) => current + 1);
        if (attempts >= MaxAttempts)
        {
            await PublishToDlqAsync(cr, ex);
            CommitAndClearAttempts(cr, messageKey);
            return;
        }

        logger.LogWarning(ex, "Retryable failure (attempt {Attempt}/{Max}). Partition={Partition} Offset={Offset}", attempts, MaxAttempts, cr.Partition, cr.Offset);
        SeekForRetry(cr);
        await Task.Delay(RandomJitter(200, 600), ct);
    }

    private void SeekForRetry(ConsumeResult<string, string> cr)
    {
        try
        {
            consumer.Seek(cr.TopicPartitionOffset);
        }
        catch (KafkaException ex)
        {
            logger.LogWarning(
                ex,
                "Failed to seek Kafka consumer back to Partition={Partition} Offset={Offset} for retry.",
                cr.Partition,
                cr.Offset);
        }
    }

    private void CommitAndClearAttempts(ConsumeResult<string, string> cr, string messageKey)
    {
        consumer.Commit(cr);
        ClearAttempts(messageKey);
    }

    private async Task PublishToDlqAsync(ConsumeResult<string, string> cr, Exception ex)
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
                { "x-original-topic", System.Text.Encoding.UTF8.GetBytes(_topicName) },
                { "x-exception", System.Text.Encoding.UTF8.GetBytes(ex.Message) }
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

    private static string GetMessageKey(ConsumeResult<string, string> cr) =>
        $"{cr.Topic}:{cr.Partition.Value}:{cr.Offset.Value}";

    private void ClearAttempts(string messageKey) =>
        _attemptCounts.TryRemove(messageKey, out _);

    private static int RandomJitter(int minMs, int maxMs)
        => Random.Shared.Next(minMs, maxMs);
}
