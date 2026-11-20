using System.Text.Json;
using Confluent.Kafka;
using InboxHero.Shared.Aspire;
using InboxHero.Shared.Contracts.Analytics;
using InboxHero.Shared.Contracts.Messaging;

namespace InboxHero.AnalyticsService.Infrastructure;

public sealed class KafkaTrackingEventPublisher(
    IProducer<string, string> producer,
    ILogger<KafkaTrackingEventPublisher>? logger = null) : ITrackingEventPublisher
{
    private const int MaxQueueFullRetries = 3;
    private static readonly TimeSpan QueuePollTimeout = TimeSpan.FromMilliseconds(50);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public ValueTask EnqueueEventAsync(AnalyticsEventIngested evt, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var message = BuildMessage(evt);
        if (TryProduceOnce(message, evt.EventType))
        {
            return ValueTask.CompletedTask;
        }

        return ProduceWithBackpressureAsync(message, evt.EventType, ct);
    }

    private static Message<string, string> BuildMessage(AnalyticsEventIngested evt)
    {
        var envelope = new OutboxEnvelope
        {
            Id = Guid.CreateVersion7().ToString(),
            Type = nameof(AnalyticsEventIngested),
            Payload = JsonSerializer.Serialize(evt, JsonOptions),
            TenantId = evt.TenantId,
            OccurredOn = DateTime.UtcNow
        };

        return new Message<string, string>
        {
            Key = evt.CampaignId.ToString(),
            Value = JsonSerializer.Serialize(envelope, JsonOptions)
        };
    }

    private bool TryProduceOnce(Message<string, string> message, AnalyticsEventType eventType)
    {
        try
        {
            producer.Produce(TopicNames.AnalyticsEvents, message, report =>
            {
                if (report.Error.IsError)
                {
                    logger?.LogWarning("Buffered Kafka tracking delivery failed for {EventType}: {Reason}",
                        eventType, report.Error.Reason);
                }
            });
            return true;
        }
        catch (ProduceException<string, string> ex) when (ex.Error.Code == ErrorCode.Local_QueueFull)
        {
            return false;
        }
    }

    private async ValueTask ProduceWithBackpressureAsync(
        Message<string, string> message,
        AnalyticsEventType eventType,
        CancellationToken ct)
    {
        for (var attempt = 0; attempt < MaxQueueFullRetries; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            producer.Poll(QueuePollTimeout);
            if (TryProduceOnce(message, eventType))
            {
                return;
            }
        }

        logger?.LogDebug("Kafka local queue remained full for {EventType}; awaiting ProduceAsync backpressure", eventType);
        await producer.ProduceAsync(TopicNames.AnalyticsEvents, message, ct);
    }
}
