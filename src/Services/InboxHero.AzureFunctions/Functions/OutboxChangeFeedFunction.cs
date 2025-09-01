using System.Text.Json;

using Confluent.Kafka;

using InboxHero.AzureFunctions.Models;

using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace InboxHero.AzureFunctions;

public sealed class OutboxChangeFeedFunction(IProducer<string, string> producer, ILogger<OutboxChangeFeedFunction> logger)
{
    private const string TopicName = "contact-events";
    private readonly IProducer<string, string> _producer = producer;
    private readonly ILogger<OutboxChangeFeedFunction> _logger = logger;

    // Persist updated documents by returning them; output binding is on the method.
    [Function("OutboxChangeFeed")]
    [CosmosDBOutput(
        databaseName: "InboxHero.ContactsApi",
        containerName: "Contacts",
        Connection = "cosmos")]
    public async Task<List<OutboxMessageDocument>> RunAsync(
        [CosmosDBTrigger(
            databaseName: "InboxHero.ContactsApi",
            containerName: "Contacts",
            Connection = "cosmos",
            LeaseContainerName = "leases",
            CreateLeaseContainerIfNotExists = true,
            StartFromBeginning = true)]
        IReadOnlyList<OutboxMessageDocument> changes,
        CancellationToken cancellationToken)
    {
        var toPersist = new List<OutboxMessageDocument>();
        if (changes is null || changes.Count == 0)
            return toPersist;

        foreach (var outbox in changes)
        {
            try
            {
                if (outbox is null || string.IsNullOrWhiteSpace(outbox.Type) || string.IsNullOrWhiteSpace(outbox.Payload))
                    continue;
                if (outbox.Processed)
                    continue;

                var kafkaValue = JsonSerializer.Serialize(outbox);
                var key = $"{outbox.TenantId}:{outbox.Id}";

                await _producer.ProduceAsync(
                    TopicName,
                    new Message<string, string> { Key = key, Value = kafkaValue },
                    cancellationToken);

                outbox.Processed = true;
                toPersist.Add(outbox);

                _logger.LogInformation("Published outbox to Kafka and marked processed (type={Type}, id={Id}).",
                    outbox.Type, outbox.Id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed publishing outbox (id={Id}).", outbox?.Id);
            }
        }

        // Returned items are written back to Cosmos via the output binding
        return toPersist;
    }
}
