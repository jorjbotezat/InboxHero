using System.Text.Json;

using Confluent.Kafka;

using InboxHero.Shared.Contracts.Messaging;
using InboxHero.Shared.Outbox;

using MediatR;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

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
    private const string RetryHeader = "x-attempts";
    private const int MaxAttempts = 5;

    private readonly IdempotencyStore _idempotency = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        consumer.Subscribe(_topicName);
        logger.LogInformation("Kafka consumer subscribed to topic {Topic}", _topicName);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                ConsumeResult<string, string>? cr = null;
                try
                {
                    cr = consumer.Consume(stoppingToken);
                    if (cr is null || cr.IsPartitionEOF) continue;

                    await HandleMessageAsync(cr, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (ConsumeException ex)
                {
                    logger.LogError(ex, "Kafka consume error: {Reason}", ex.Error.Reason);
                    await Task.Delay(500, stoppingToken);
                }
                catch (Exception ex)
                {
                    if (cr is not null)
                        logger.LogError(ex, "Unhandled error processing message Partition={Partition} Offset={Offset}", cr.Partition, cr.Offset);
                    else
                        logger.LogError(ex, "Unhandled error in consumer loop");
                    await Task.Delay(RandomJitter(1000, 2500), stoppingToken);
                }
            }
        }
        finally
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
    }

    private async Task HandleMessageAsync(ConsumeResult<string, string> cr, CancellationToken ct)
    {
        var raw = cr.Message.Value;
        if (string.IsNullOrWhiteSpace(raw))
        {
            consumer.Commit(cr);
            return;
        }

        try
        {
            var envelope = JsonSerializer.Deserialize<OutboxEnvelope>(raw, JsonOptions)
                ?? throw new InvalidOperationException("Envelope deserialized null.");

            if (string.IsNullOrWhiteSpace(envelope.Type) || string.IsNullOrWhiteSpace(envelope.Payload))
            {
                logger.LogWarning("Discarding malformed envelope Partition={Partition} Offset={Offset}", cr.Partition, cr.Offset);
                consumer.Commit(cr);
                return;
            }

            if (!eventTypeResolver.TryResolve(envelope.Type, out var eventType) || eventType is null)
            {
                logger.LogDebug("Skipping unregistered event type {Type}. Partition={Partition} Offset={Offset}", envelope.Type, cr.Partition, cr.Offset);
                consumer.Commit(cr);
                return;
            }

            // Idempotency guard: skip messages already processed by this instance.
            if (_idempotency.HasBeenProcessed(envelope.Id))
            {
                logger.LogDebug("Skipping duplicate message (id={Id}). Partition={Partition} Offset={Offset}", envelope.Id, cr.Partition, cr.Offset);
                consumer.Commit(cr);
                return;
            }

            var domainEvent = JsonSerializer.Deserialize(envelope.Payload, eventType, JsonOptions);
            if (domainEvent is null)
            {
                logger.LogWarning("Payload deserialization returned null for {Type}. Partition={Partition} Offset={Offset}", envelope.Type, cr.Partition, cr.Offset);
                consumer.Commit(cr);
                return;
            }

            // Create a scope to resolve scoped services like IMediator and its handlers
            await using var scope = serviceProvider.CreateAsyncScope();
            var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
            await mediator.Send(domainEvent, ct);

            _idempotency.MarkProcessed(envelope.Id);
            consumer.Commit(cr);
        }
        catch (Exception ex)
        {
            var attempts = GetAttempts(cr.Message.Headers);
            if (attempts >= MaxAttempts)
            {
                await PublishToDlqAsync(cr, ex);
                consumer.Commit(cr);
                return;
            }

            SetAttempts(cr.Message.Headers, attempts + 1);
            logger.LogWarning(ex, "Retryable failure (attempt {Attempt}/{Max}). Partition={Partition} Offset={Offset}", attempts + 1, MaxAttempts, cr.Partition, cr.Offset);
            // Let it re-deliver by NOT committing.
            await Task.Delay(RandomJitter(200, 600), ct);
        }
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

    private static int GetAttempts(Headers headers)
    {
        if (headers.TryGetLastBytes(RetryHeader, out var valueBytes) && valueBytes is not null)
        {
            if (int.TryParse(System.Text.Encoding.UTF8.GetString(valueBytes), out var v))
                return v;
        }
        return 0;
    }

    private static void SetAttempts(Headers headers, int attempts)
    {
        headers.Remove(RetryHeader);
        headers.Add(RetryHeader, System.Text.Encoding.UTF8.GetBytes(attempts.ToString()));
    }

    private static int RandomJitter(int minMs, int maxMs)
        => Random.Shared.Next(minMs, maxMs);
}
