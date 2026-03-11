using System.Text.Json;

using Confluent.Kafka;

using InboxHero.Shared.Contracts.Messaging;

namespace InboxHero.EmailSendingService.Infrastructure;

// Direct Kafka publish — approved exception to the Outbox rule (this service has no database).
public sealed class KafkaEmailEventPublisher(IProducer<string, string> producer) : IEmailEventPublisher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task PublishEmailInProgressAsync(EmailInProgressEvent evt, CancellationToken ct = default) =>
        PublishAsync(evt.CampaignId, evt.TenantId, evt, ct);

    public Task PublishEmailSentAsync(EmailSentEvent evt, CancellationToken ct = default) =>
        PublishAsync(evt.CampaignId, evt.TenantId, evt, ct);

    public Task PublishEmailFailedAsync(EmailFailedEvent evt, CancellationToken ct = default) =>
        PublishAsync(evt.CampaignId, evt.TenantId, evt, ct);

    public Task PublishCampaignCompletedAsync(CampaignEmailsCompletedEvent evt, CancellationToken ct = default) =>
        PublishAsync(evt.CampaignId, evt.TenantId, evt, ct);

    private async Task PublishAsync<T>(Guid campaignId, Guid tenantId, T evt, CancellationToken ct)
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

        await producer.ProduceAsync(TopicNames.EmailEvents, message, ct);
    }
}
