using System.Text.Json;
using Confluent.Kafka;
using FluentAssertions;
using InboxHero.AnalyticsService.Infrastructure;
using InboxHero.AnalyticsService.Infrastructure.DbContexts;
using InboxHero.Shared.Contracts.Analytics;
using InboxHero.Shared.Contracts.Emails;
using InboxHero.Shared.Contracts.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace InboxHero.AnalyticsService.Tests.Infrastructure;

public sealed class BatchAnalyticsEventsConsumerTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task ProcessBatchAsync_ProcessesEmailSentAndFailedAndAnalyticsEvents_AndCommitsOffsets()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddDbContext<AnalyticsDbContext>(options =>
            options.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        var sp = services.BuildServiceProvider();
        var scopeFactory = sp.GetRequiredService<IServiceScopeFactory>();

        var consumerMock = Substitute.For<IConsumer<string, string>>();
        var batchConsumer = new BatchAnalyticsEventsConsumer(
            "localhost:9092",
            "test-group",
            "test-topic",
            scopeFactory,
            NullLogger<BatchAnalyticsEventsConsumer>.Instance,
            consumer: consumerMock);

        var campaignId = Guid.NewGuid();
        var contact1 = Guid.NewGuid();
        var contact2 = Guid.NewGuid();
        var tenantId = Guid.NewGuid();

        var sentEvent = new EmailSentEvent(campaignId, tenantId, contact1, DateTime.UtcNow);
        var sentEnvelope = new OutboxEnvelope
        {
            Id = Guid.NewGuid().ToString(),
            Type = nameof(EmailSentEvent),
            Payload = JsonSerializer.Serialize(sentEvent, JsonOptions)
        };

        var failedEvent = new EmailFailedEvent(campaignId, tenantId, contact2, "Bounce", DateTime.UtcNow);
        var failedEnvelope = new OutboxEnvelope
        {
            Id = Guid.NewGuid().ToString(),
            Type = nameof(EmailFailedEvent),
            Payload = JsonSerializer.Serialize(failedEvent, JsonOptions)
        };

        var ingestedEvent = new AnalyticsEventIngested(
            "ingested-1",
            AnalyticsEventType.EmailOpened,
            campaignId,
            contact1,
            tenantId,
            DateTimeOffset.UtcNow,
            null,
            null,
            null,
            null);
        var ingestedEnvelope = new OutboxEnvelope
        {
            Id = Guid.NewGuid().ToString(),
            Type = nameof(AnalyticsEventIngested),
            Payload = JsonSerializer.Serialize(ingestedEvent, JsonOptions)
        };

        var tp = new TopicPartition("test-topic", 0);
        var batch = new List<ConsumeResult<string, string>>
        {
            new()
            {
                TopicPartitionOffset = new TopicPartitionOffset(tp, 10),
                Message = new Message<string, string> { Value = JsonSerializer.Serialize(sentEnvelope, JsonOptions) }
            },
            new()
            {
                TopicPartitionOffset = new TopicPartitionOffset(tp, 11),
                Message = new Message<string, string> { Value = JsonSerializer.Serialize(failedEnvelope, JsonOptions) }
            },
            new()
            {
                TopicPartitionOffset = new TopicPartitionOffset(tp, 12),
                Message = new Message<string, string> { Value = JsonSerializer.Serialize(ingestedEnvelope, JsonOptions) }
            }
        };

        // Act
        await batchConsumer.ProcessBatchAsync(consumerMock, batch, CancellationToken.None);

        // Assert
        consumerMock.Received(1).Commit(Arg.Is<IEnumerable<TopicPartitionOffset>>(offsets =>
            offsets.Single().Topic == "test-topic" &&
            offsets.Single().Partition.Value == 0 &&
            offsets.Single().Offset.Value == 13)); // 12 + 1
    }
}
