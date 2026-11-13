using System.Text.Json;
using Confluent.Kafka;
using InboxHero.Shared.Aspire;
using InboxHero.Shared.Contracts.Analytics;
using InboxHero.Shared.Contracts.Messaging;

namespace InboxHero.AnalyticsService.Infrastructure;

public sealed class KafkaTrackingEventPublisher(IProducer<string, string> producer) : ITrackingEventPublisher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async ValueTask EnqueueEventAsync(AnalyticsEventIngested evt, CancellationToken ct = default)
    {
        var envelope = new OutboxEnvelope
        {
            Id = Guid.CreateVersion7().ToString(),
            Type = nameof(AnalyticsEventIngested),
            Payload = JsonSerializer.Serialize(evt, JsonOptions),
            TenantId = evt.TenantId,
            OccurredOn = DateTime.UtcNow
        };

        var message = new Message<string, string>
        {
            Key = evt.CampaignId.ToString(),
            Value = JsonSerializer.Serialize(envelope, JsonOptions)
        };

        await producer.ProduceAsync(TopicNames.AnalyticsEvents, message, ct);
    }
}
