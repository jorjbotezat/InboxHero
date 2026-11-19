using System.Text.Json;
using Akka.Actor;
using Akka.Hosting;
using Confluent.Kafka;
using InboxHero.ContactManagementApi.Infrastructure.Import.Actors;
using InboxHero.ContactManagementApi.Infrastructure.Import.Actors.Messages;
using InboxHero.Shared.Contracts.Messaging;

namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public sealed class CsvImportJobDispatcher(
    IRequiredActor<ImportCoordinatorActor> coordinatorActor,
    IProducer<string, string>? kafkaProducer,
    ILogger<CsvImportJobDispatcher> logger) : ICsvImportJobDispatcher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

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
                    Payload = JsonSerializer.Serialize(evt, JsonOptions),
                    TenantId = tenantId,
                    OccurredOn = DateTime.UtcNow
                };

                await kafkaProducer.ProduceAsync(
                    TopicNames.ContactImportEvents,
                    new Message<string, string>
                    {
                        Key = $"{tenantId:N}:{jobId:N}",
                        Value = JsonSerializer.Serialize(envelope, JsonOptions)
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
