namespace InboxHero.EmailSendingService.Infrastructure;

// Direct Kafka publish — approved exception to the Outbox rule (this service has no database).
public sealed class KafkaEmailEventPublisher(
    IProducer<string, string> producer,
    ILogger<KafkaEmailEventPublisher>? logger = null) : IEmailEventPublisher
{
    private const int MaxQueueFullRetries = 3;
    private static readonly TimeSpan QueuePollTimeout = TimeSpan.FromMilliseconds(50);

    public Task PublishEmailSentAsync(EmailSentEvent evt, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return ProduceBufferedAsync(TopicNames.EmailEvents, evt.CampaignId, evt.TenantId, evt, ct);
    }

    public Task PublishEmailFailedAsync(EmailFailedEvent evt, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return ProduceBufferedAsync(TopicNames.EmailEvents, evt.CampaignId, evt.TenantId, evt, ct);
    }

    public Task PublishCampaignCompletedAsync(CampaignEmailsCompletedEvent evt, CancellationToken ct = default) =>
        PublishAsync(TopicNames.EmailEvents, evt.CampaignId, evt.TenantId, evt, ct);

    public Task PublishCampaignFailedAsync(CampaignFailedEvent evt, CancellationToken ct = default) =>
        PublishAsync(TopicNames.EmailEvents, evt.CampaignId, evt.TenantId, evt, ct);

    public Task PublishJourneyBatchCompletedAsync(JourneyBatchEmailsCompletedEvent evt, CancellationToken ct = default) =>
        PublishAsync(TopicNames.EmailEvents, evt.CampaignId, evt.TenantId, evt, ct);

    private Task ProduceBufferedAsync<T>(string topic, Guid campaignId, Guid tenantId, T evt, CancellationToken ct)
        where T : class
    {
        var message = BuildMessage(campaignId, tenantId, evt);
        if (TryProduceOnce(topic, message, typeof(T).Name))
        {
            return Task.CompletedTask;
        }

        return ProduceWithBackpressureAsync(topic, message, typeof(T).Name, ct);
    }

    private bool TryProduceOnce(string topic, Message<string, string> message, string eventTypeName)
    {
        try
        {
            producer.Produce(topic, message, report =>
            {
                if (report.Error.IsError)
                {
                    logger?.LogWarning("Buffered Kafka delivery failed for {Topic} ({EventType}): {Reason}",
                        topic, eventTypeName, report.Error.Reason);
                }
            });
            return true;
        }
        catch (ProduceException<string, string> ex) when (ex.Error.Code == ErrorCode.Local_QueueFull)
        {
            return false;
        }
    }

    private async Task ProduceWithBackpressureAsync(
        string topic,
        Message<string, string> message,
        string eventTypeName,
        CancellationToken ct)
    {
        for (var attempt = 0; attempt < MaxQueueFullRetries; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            producer.Poll(QueuePollTimeout);
            if (TryProduceOnce(topic, message, eventTypeName))
            {
                return;
            }
        }

        logger?.LogDebug("Kafka local queue remained full for {Topic} ({EventType}); awaiting ProduceAsync backpressure",
            topic, eventTypeName);
        await producer.ProduceAsync(topic, message, ct);
    }

    private async Task PublishAsync<T>(string topic, Guid campaignId, Guid tenantId, T evt, CancellationToken ct)
        where T : class
    {
        var message = BuildMessage(campaignId, tenantId, evt);
        await producer.ProduceAsync(topic, message, ct);
    }

    private static Message<string, string> BuildMessage<T>(Guid campaignId, Guid tenantId, T evt)
        where T : class
    {
        var envelope = new OutboxEnvelope
        {
            Id = Guid.CreateVersion7().ToString(),
            Type = typeof(T).Name,
            Payload = JsonSerializer.Serialize(evt, JsonSerializerOptions.Web),
            TenantId = tenantId,
            OccurredOn = DateTime.UtcNow,
        };

        return new Message<string, string>
        {
            Key = campaignId.ToString(),
            Value = JsonSerializer.Serialize(envelope, JsonSerializerOptions.Web),
        };
    }
}
