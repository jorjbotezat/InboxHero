using Confluent.Kafka;

using FluentAssertions;

using InboxHero.Shared.Outbox;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using NSubstitute;

using Xunit;

namespace InboxHero.Shared.Tests.Outbox;

public sealed class RelationalOutboxProcessorBaseTests
{
    [Fact]
    public void Constructor_ThrowsArgumentException_WhenTopicNameIsBlank()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var producer = Substitute.For<IProducer<string, string>>();
        var logger = Substitute.For<ILogger>();

        var act = () => new TestOutboxProcessor(services, producer, logger, "   ");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task ExecuteAsync_HandlesBatchErrorAndStopsGracefullyOnCancellation()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var producer = Substitute.For<IProducer<string, string>>();
        var logger = Substitute.For<ILogger>();
        var processor = new TestOutboxProcessor(services, producer, logger, "outbox-topic", batchSize: 10, pollingIntervalMs: 10);

        using var cts = new CancellationTokenSource();
        await processor.StartAsync(cts.Token);
        await Task.Delay(50);
        await cts.CancelAsync();
        await processor.StopAsync(CancellationToken.None);

        processor.Topic.Should().Be("outbox-topic");
        processor.ConfiguredBatchSize.Should().Be(10);
        processor.ConfiguredProducer.Should().BeSameAs(producer);
    }

    private sealed class DummyOutboxDbContext(DbContextOptions<DummyOutboxDbContext> options)
        : DbContext(options), IOutboxDbContext
    {
        public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    }

    private sealed class TestOutboxProcessor(
        IServiceProvider serviceProvider,
        IProducer<string, string> producer,
        ILogger logger,
        string topicName,
        int batchSize = 50,
        int pollingIntervalMs = 5_000)
        : RelationalOutboxProcessorBase<DummyOutboxDbContext>(
            serviceProvider, producer, logger, topicName, batchSize, pollingIntervalMs)
    {
        public string Topic => TopicName;

        public int ConfiguredBatchSize => BatchSize;

        public IProducer<string, string> ConfiguredProducer => Producer;

        protected override string ProcessorName => nameof(TestOutboxProcessor);

        protected override Task<List<OutboxMessage>> FetchUnprocessedBatchAsync(
            DummyOutboxDbContext dbContext,
            CancellationToken ct) =>
            Task.FromResult(new List<OutboxMessage>());

        protected override Task<HashSet<string>> PublishBatchAsync(
            IReadOnlyList<OutboxMessage> messages,
            CancellationToken ct) =>
            Task.FromResult(new HashSet<string>());
    }
}
