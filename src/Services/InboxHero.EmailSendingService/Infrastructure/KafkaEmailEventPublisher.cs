using Confluent.Kafka;
using InboxHero.Shared.Contracts.Analytics;
using InboxHero.Shared.Contracts.Messaging;

namespace InboxHero.EmailSendingService.Infrastructure;

// Direct Kafka publish — approved exception to the Outbox rule (this service has no database).
public sealed class KafkaEmailEventPublisher(IProducer<string, string> producer) : IEmailEventPublisher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task PublishEmailSentAsync(EmailSentEvent evt, CancellationToken ct = default) =>
        PublishAsync(TopicNames.EmailEvents, evt.CampaignId, evt.TenantId, evt, ct);

    public Task PublishEmailFailedAsync(EmailFailedEvent evt, CancellationToken ct = default) =>
        PublishAsync(TopicNames.EmailEvents, evt.CampaignId, evt.TenantId, evt, ct);

    public Task PublishCampaignCompletedAsync(CampaignEmailsCompletedEvent evt, CancellationToken ct = default) =>
        PublishAsync(TopicNames.EmailEvents, evt.CampaignId, evt.TenantId, evt, ct);

    public async Task PublishAnalyticsEventAsync(AnalyticsEventIngested evt, CancellationToken ct = default)
    {
        var envelope = new OutboxEnvelope
        {
            Id = Guid.CreateVersion7().ToString(),
            Type = nameof(AnalyticsEventIngested),
            Payload = JsonSerializer.Serialize(evt, JsonOptions),
            TenantId = evt.TenantId,
            OccurredOn = DateTime.UtcNow,
        };

        var message = new Message<string, string>
        {
            Key = evt.CampaignId.ToString(),
            Value = JsonSerializer.Serialize(envelope, JsonOptions),
        };

        await producer.ProduceAsync(TopicNames.AnalyticsEvents, message, ct);
    }

    private async Task PublishAsync<T>(string topic, Guid campaignId, Guid tenantId, T evt, CancellationToken ct)
        where T : class
    {
        var envelope = new OutboxEnvelope
        {
            Id = Guid.CreateVersion7().ToString(),
            Type = typeof(T).Name,
            Payload = JsonSerializer.Serialize(evt, JsonOptions),
            TenantId = tenantId,
            OccurredOn = DateTime.UtcNow,
        };

        var message = new Message<string, string>
        {
            Key = campaignId.ToString(),
            Value = JsonSerializer.Serialize(envelope, JsonOptions),
        };

        await producer.ProduceAsync(topic, message, ct);
    }
}
