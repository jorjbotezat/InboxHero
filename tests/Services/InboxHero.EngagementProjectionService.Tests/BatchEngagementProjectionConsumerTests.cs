using System.Text.Json;
using Confluent.Kafka;
using Elastic.Clients.Elasticsearch;
using FluentAssertions;
using InboxHero.EngagementProjectionService.Infrastructure;
using InboxHero.Shared.Contracts.Analytics;
using InboxHero.Shared.Contracts.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace InboxHero.EngagementProjectionService.Tests;

public sealed class BatchEngagementProjectionConsumerTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task ProcessBatchAsync_CommitsOffsets_WhenBatchIsProcessed()
    {
        // Arrange
        var esClient = Substitute.For<ElasticsearchClient>();
        var consumerMock = Substitute.For<IConsumer<string, string>>();

        var batchConsumer = new BatchEngagementProjectionConsumer(
            "localhost:9092",
            "test-group",
            "test-topic",
            esClient,
            NullLogger<BatchEngagementProjectionConsumer>.Instance,
            consumer: consumerMock);

        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();

        var evt = new AnalyticsEventIngested(
            "id-1",
            AnalyticsEventType.EmailOpened,
            campaignId,
            contactId,
            tenantId,
            DateTimeOffset.UtcNow,
            null, null, null, null);

        var envelope = new OutboxEnvelope
        {
            Id = Guid.NewGuid().ToString(),
            Type = nameof(AnalyticsEventIngested),
            Payload = JsonSerializer.Serialize(evt, JsonOptions)
        };

        var tp = new TopicPartition("test-topic", 0);
        var batch = new List<ConsumeResult<string, string>>
        {
            new()
            {
                TopicPartitionOffset = new TopicPartitionOffset(tp, 42),
                Message = new Message<string, string> { Value = JsonSerializer.Serialize(envelope, JsonOptions) }
            }
        };

        // Act
        await batchConsumer.ProcessBatchAsync(consumerMock, batch, CancellationToken.None);

        // Assert
        consumerMock.Received(1).Commit(Arg.Is<IEnumerable<TopicPartitionOffset>>(offsets =>
            offsets.Single().Topic == "test-topic" &&
            offsets.Single().Partition.Value == 0 &&
            offsets.Single().Offset.Value == 43)); // 42 + 1
    }
}
