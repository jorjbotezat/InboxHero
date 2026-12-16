namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public sealed class CsvImportJobDispatcher(
    IRequiredActor<ImportCoordinatorActor> coordinatorActor,
    IProducer<string, string>? kafkaProducer,
    ILogger<CsvImportJobDispatcher> logger) : ICsvImportJobDispatcher
{

    public async Task DispatchStartJobAsync(Guid tenantId, Guid jobId, CancellationToken cancellationToken = default)
    {
        if (kafkaProducer is not null)
        {
            try
            {
                var evt = new ContactImportJobQueuedEvent(tenantId, jobId, DateTime.UtcNow);
                var envelope = new OutboxEnvelope
                {
                    Id = Guid.NewGuid().ToString(),
                    Type = nameof(ContactImportJobQueuedEvent),
                    Payload = JsonSerializer.Serialize(evt, ContactManagementJsonContext.Default.ContactImportJobQueuedEvent),
                    TenantId = tenantId,
                    OccurredOn = DateTime.UtcNow
                };

                await kafkaProducer.ProduceAsync(
                    TopicNames.ContactImportEvents,
                    new Message<string, string>
                    {
                        Key = $"{tenantId:N}:{jobId:N}",
                        Value = JsonSerializer.Serialize(envelope, JsonSerializerOptions.Web)
                    },
                    cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Failed publishing ContactImportJobQueuedEvent to Kafka for JobId={JobId}; starting actor directly.", jobId);
            }
        }

        coordinatorActor.ActorRef.Tell(new StartCsvImportJobMessage(tenantId, jobId));
    }
}
