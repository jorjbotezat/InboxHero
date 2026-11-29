using System.Reflection;

using Confluent.Kafka;

using FluentAssertions;

using InboxHero.Shared.Outbox;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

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
        await Task.Delay(50, TestContext.Current.CancellationToken);
        await cts.CancelAsync();
        await processor.StopAsync(CancellationToken.None);

        processor.Topic.Should().Be("outbox-topic");
        processor.ConfiguredBatchSize.Should().Be(10);
        processor.ConfiguredProducer.Should().BeSameAs(producer);
    }

    [Fact]
    public async Task SqlOutboxProcessor_PublishBatchAsync_ProducesAndFlushesMessages()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var producer = Substitute.For<IProducer<string, string>>();
        var logger = NullLogger<SqlOutboxProcessor<DummyOutboxDbContext>>.Instance;
        var processor = new SqlOutboxProcessor<DummyOutboxDbContext>(services, producer, logger, "sql-topic");

        var msg = CreateSampleMessage();
        var failed = await InvokePublishBatchAsync(processor, [msg]);

        GetProcessorName(processor).Should().Be("SqlOutboxProcessor");
        failed.Should().BeEmpty();
        producer.Received(1).Produce(
            "sql-topic",
            Arg.Any<Message<string, string>>(),
            Arg.Any<Action<DeliveryReport<string, string>>>());
        producer.Received(1).Flush(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SqlOutboxProcessor_PublishBatchAsync_RecordsFailureOnProduceException()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var producer = Substitute.For<IProducer<string, string>>();
        producer
            .When(p => p.Produce("sql-topic", Arg.Any<Message<string, string>>(), Arg.Any<Action<DeliveryReport<string, string>>>()))
            .Do(_ => throw new ProduceException<string, string>(
                new Error(ErrorCode.Local_QueueFull, "queue full"),
                new DeliveryResult<string, string>()));
        var logger = NullLogger<SqlOutboxProcessor<DummyOutboxDbContext>>.Instance;
        var processor = new SqlOutboxProcessor<DummyOutboxDbContext>(services, producer, logger, "sql-topic");

        var msg = CreateSampleMessage();
        var failed = await InvokePublishBatchAsync(processor, [msg]);

        failed.Should().Contain(msg.Id);
        msg.Error.Should().Be("queue full");
        msg.RetryCount.Should().Be(1);
    }

    [Fact]
    public async Task SqlOutboxProcessor_PublishBatchAsync_RecordsFailureOnDeliveryReportError()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var producer = Substitute.For<IProducer<string, string>>();
        producer
            .When(p => p.Produce("sql-topic", Arg.Any<Message<string, string>>(), Arg.Any<Action<DeliveryReport<string, string>>>()))
            .Do(callInfo =>
            {
                var callback = callInfo.Arg<Action<DeliveryReport<string, string>>>();
                callback(new DeliveryReport<string, string>
                {
                    Error = new Error(ErrorCode.Local_MsgTimedOut, "delivery timed out")
                });
            });
        var logger = NullLogger<SqlOutboxProcessor<DummyOutboxDbContext>>.Instance;
        var processor = new SqlOutboxProcessor<DummyOutboxDbContext>(services, producer, logger, "sql-topic");

        var msg = CreateSampleMessage();
        var failed = await InvokePublishBatchAsync(processor, [msg]);

        failed.Should().Contain(msg.Id);
        msg.Error.Should().Be("delivery timed out");
        msg.RetryCount.Should().Be(1);
    }

    [Fact]
    public async Task NpgsqlOutboxProcessor_PublishBatchAsync_ProducesAndRecordsFailures()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var producer = Substitute.For<IProducer<string, string>>();
        var logger = NullLogger<NpgsqlOutboxProcessor<DummyOutboxDbContext>>.Instance;
        var processor = new NpgsqlOutboxProcessor<DummyOutboxDbContext>(services, producer, logger, "npgsql-topic");

        var okMsg = CreateSampleMessage();
        var failedOk = await InvokePublishBatchAsync(processor, [okMsg]);
        GetProcessorName(processor).Should().Be("NpgsqlOutboxProcessor");
        failedOk.Should().BeEmpty();
        await producer.Received(1).ProduceAsync("npgsql-topic", Arg.Any<Message<string, string>>(), Arg.Any<CancellationToken>());

        producer
            .ProduceAsync("npgsql-topic", Arg.Any<Message<string, string>>(), Arg.Any<CancellationToken>())
            .Returns<Task<DeliveryResult<string, string>>>(_ => throw new ProduceException<string, string>(
                new Error(ErrorCode.BrokerNotAvailable, "broker down"),
                new DeliveryResult<string, string>()));

        var failMsg = CreateSampleMessage();
        var failedErr = await InvokePublishBatchAsync(processor, [failMsg]);
        failedErr.Should().Contain(failMsg.Id);
        failMsg.Error.Should().Be("broker down");
    }

    private static OutboxMessage CreateSampleMessage() =>
        new()
        {
            Id = Guid.NewGuid().ToString(),
            Type = "TestEvent",
            Payload = "{}",
            TenantId = Guid.NewGuid(),
            OccurredOn = DateTime.UtcNow
        };

    private static string GetProcessorName(object processor)
    {
        var prop = processor.GetType().GetProperty(
            "ProcessorName",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (string)prop.GetValue(processor)!;
    }

    private static Task<HashSet<string>> InvokePublishBatchAsync(
        object processor,
        IReadOnlyList<OutboxMessage> messages)
    {
        var method = processor.GetType().GetMethod(
            "PublishBatchAsync",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (Task<HashSet<string>>)method.Invoke(processor, [messages, CancellationToken.None])!;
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
