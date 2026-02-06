using Confluent.Kafka;

using InboxHero.AzureFunctions.Models;
using InboxHero.Shared.Aspire;

using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace InboxHero.AzureFunctions;

public sealed class PublishSegmentEvents(IProducer<string, string> producer, ILogger<PublishSegmentEvents> logger)
{

    [Function("PublishSegmentEvents")]
    [CosmosDBOutput(
        databaseName: ResourceNames.CosmosDatabase.Segmentation,
        containerName: ResourceNames.CosmosContainer.Segments,
        Connection = ResourceNames.Cosmos)]
    public async Task<List<OutboxMessageDocument>> RunAsync(
        [CosmosDBTrigger(
            databaseName: ResourceNames.CosmosDatabase.Segmentation,
            containerName: ResourceNames.CosmosContainer.Segments,
            Connection = ResourceNames.Cosmos,
            LeaseContainerName = "leases",
            CreateLeaseContainerIfNotExists = true)]
        IReadOnlyList<OutboxMessageDocument> changes,
        CancellationToken cancellationToken)
    {
        return OutboxPublisher.PublishBatch(changes, TopicNames.SegmentEvents, producer, logger, cancellationToken);
    }
}
