using Confluent.Kafka;

using InboxHero.AzureFunctions.Models;
using InboxHero.Shared.Aspire;

using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace InboxHero.AzureFunctions;

public sealed class PublishContactsEvents(IProducer<string, string> producer, ILogger<PublishContactsEvents> logger)
{

    [Function("PublishContactsEvents")]
    [CosmosDBOutput(
        databaseName: ResourceNames.CosmosDatabase.Contacts,
        containerName: ResourceNames.CosmosContainer.Contacts,
        Connection = ResourceNames.Cosmos)]
    public async Task<List<OutboxMessageDocument>> RunAsync(
        [CosmosDBTrigger(
            databaseName: ResourceNames.CosmosDatabase.Contacts,
            containerName: ResourceNames.CosmosContainer.Contacts,
            Connection = ResourceNames.Cosmos,
            LeaseContainerName = "leases",
            CreateLeaseContainerIfNotExists = true)]
        IReadOnlyList<OutboxMessageDocument> changes,
        CancellationToken cancellationToken)
    {
        return OutboxPublisher.PublishBatch(changes, TopicNames.ContactEvents, producer, logger, cancellationToken);
    }
}
