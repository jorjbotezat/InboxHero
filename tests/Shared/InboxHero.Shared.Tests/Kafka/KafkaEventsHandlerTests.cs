namespace InboxHero.Shared.Tests.Kafka;

public sealed class KafkaEventsHandlerTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task ExecuteAsync_RetryableFailure_SeeksForAttemptsOneThroughFourThenPublishesToDlqAndCommitsOnFifthAttempt()
    {
        // Arrange
        var consumer = Substitute.For<IConsumer<string, string>>();
        var dlqProducer = Substitute.For<IProducer<string, string>>();
        var mediator = Substitute.For<IMediator>();
        mediator.Send(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Transient failure"));

        var cr = CreateConsumeResult(offset: 10, new TestKafkaEvent("payload-1"));
        using var cts = new CancellationTokenSource();
        var consumeCount = 0;

        consumer.Consume(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            consumeCount++;
            if (consumeCount <= 5)
            {
                return cr;
            }

            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        });

        using var serviceProvider = BuildServiceProvider(mediator);
        var handler = CreateHandler(consumer, serviceProvider, dlqProducer);

        // Act
        await handler.StartAsync(cts.Token);
        await WaitForStopAsync(handler, cts);

        // Assert
        consumer.Received(4).Seek(cr.TopicPartitionOffset);
        await dlqProducer.Received(1).ProduceAsync(
            "test-topic-dlq",
            Arg.Is<Message<string, string>>(m =>
                m.Key == cr.Message.Key &&
                m.Value == cr.Message.Value &&
                m.Headers != null &&
                m.Headers.Any(h => h.Key == "x-original-topic") &&
                m.Headers.Any(h => h.Key == "x-exception")),
            Arg.Any<CancellationToken>());
        consumer.Received(1).Commit(cr);
    }

    [Fact]
    public async Task ExecuteAsync_WhenSeekThrowsKafkaException_ContinuesRetryLoopWithoutCrashing()
    {
        // Arrange
        var consumer = Substitute.For<IConsumer<string, string>>();
        var dlqProducer = Substitute.For<IProducer<string, string>>();
        var mediator = Substitute.For<IMediator>();
        var sendAttempts = 0;
        mediator.Send(Arg.Any<object>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            sendAttempts++;
            if (sendAttempts == 1)
            {
                return Task.FromException<object?>(new InvalidOperationException("Transient failure"));
            }

            return Task.FromResult<object?>(Unit.Value);
        });

        consumer.When(c => c.Seek(Arg.Any<TopicPartitionOffset>()))
            .Do(_ => throw new KafkaException(new Error(ErrorCode.Local_State, "Rebalance in progress")));

        var cr = CreateConsumeResult(offset: 15, new TestKafkaEvent("payload-2"));
        using var cts = new CancellationTokenSource();
        var consumeCount = 0;

        consumer.Consume(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            consumeCount++;
            if (consumeCount <= 2)
            {
                return cr;
            }

            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        });

        using var serviceProvider = BuildServiceProvider(mediator);
        var handler = CreateHandler(consumer, serviceProvider, dlqProducer);

        // Act
        await handler.StartAsync(cts.Token);
        await WaitForStopAsync(handler, cts);

        // Assert
        consumer.Received(1).Seek(cr.TopicPartitionOffset);
        consumer.Received(1).Commit(cr);
        await dlqProducer.DidNotReceive().ProduceAsync(
            Arg.Any<string>(),
            Arg.Any<Message<string, string>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_OnSuccess_CommitsBeforeClearingAttemptCount()
    {
        // Arrange
        var consumer = Substitute.For<IConsumer<string, string>>();
        var dlqProducer = Substitute.For<IProducer<string, string>>();
        var mediator = Substitute.For<IMediator>();
        var sendAttempts = 0;
        mediator.Send(Arg.Any<object>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            sendAttempts++;
            if (sendAttempts <= 4)
            {
                return Task.FromException<object?>(new InvalidOperationException("Transient failure"));
            }

            return Task.FromResult<object?>(Unit.Value);
        });

        var commitAttempts = 0;
        consumer.When(c => c.Commit(Arg.Any<ConsumeResult<string, string>>()))
            .Do(_ =>
            {
                commitAttempts++;
                if (commitAttempts == 1)
                {
                    throw new InvalidOperationException("Commit failed on 5th attempt");
                }
            });

        var cr = CreateConsumeResult(offset: 20, new TestKafkaEvent("payload-3"));
        using var cts = new CancellationTokenSource();
        var consumeCount = 0;

        consumer.Consume(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            consumeCount++;
            if (consumeCount <= 5)
            {
                return cr;
            }

            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        });

        using var serviceProvider = BuildServiceProvider(mediator);
        var handler = CreateHandler(consumer, serviceProvider, dlqProducer);

        // Act
        await handler.StartAsync(cts.Token);
        await WaitForStopAsync(handler, cts);

        // Assert — If attempts had been cleared before Commit threw on attempt 5,
        // the catch block would have seen attempt=1 instead of attempt=5 and skipped DLQ.
        await dlqProducer.Received(1).ProduceAsync(
            "test-topic-dlq",
            Arg.Any<Message<string, string>>(),
            Arg.Any<CancellationToken>());
        consumer.Received(2).Commit(cr);
    }

    [Fact]
    public async Task ExecuteAsync_ValidMessage_DispatchesViaMediatorAndCommits()
    {
        // Arrange
        var consumer = Substitute.For<IConsumer<string, string>>();
        var mediator = Substitute.For<IMediator>();
        mediator.Send(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(Unit.Value));

        var cr = CreateConsumeResult(offset: 1, new TestKafkaEvent("hello"));
        using var cts = new CancellationTokenSource();
        var consumeCount = 0;

        consumer.Consume(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            consumeCount++;
            if (consumeCount == 1)
            {
                return cr;
            }

            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        });

        using var serviceProvider = BuildServiceProvider(mediator);
        var handler = CreateHandler(consumer, serviceProvider);

        // Act
        await handler.StartAsync(cts.Token);
        await WaitForStopAsync(handler, cts);

        // Assert
        consumer.Received(1).Subscribe("test-topic");
        await mediator.Received(1).Send(
            Arg.Is<object>(e => e is TestKafkaEvent && ((TestKafkaEvent)e).Value == "hello"),
            Arg.Any<CancellationToken>());
        consumer.Received(1).Commit(cr);
        consumer.Received(1).Close();
    }

    private static KafkaEventsHandler CreateHandler(
        IConsumer<string, string> consumer,
        IServiceProvider serviceProvider,
        IProducer<string, string>? dlqProducer = null)
    {
        var resolver = new OutboxEventTypeResolver();
        resolver.Register<TestKafkaEvent>();

        return new KafkaEventsHandler(
            NullLogger<KafkaEventsHandler>.Instance,
            consumer,
            serviceProvider,
            resolver,
            "test-topic",
            dlqProducer);
    }

    private static ServiceProvider BuildServiceProvider(IMediator mediator)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => mediator);
        return services.BuildServiceProvider();
    }

    private static ConsumeResult<string, string> CreateConsumeResult(long offset, TestKafkaEvent payload)
    {
        var envelope = new OutboxEnvelope
        {
            Id = Guid.NewGuid().ToString(),
            Type = nameof(TestKafkaEvent),
            Payload = JsonSerializer.Serialize(payload, JsonOptions)
        };

        return new ConsumeResult<string, string>
        {
            TopicPartitionOffset = new TopicPartitionOffset(new TopicPartition("test-topic", 0), offset),
            Message = new Message<string, string>
            {
                Key = $"key-{offset}",
                Value = JsonSerializer.Serialize(envelope, JsonOptions)
            }
        };
    }

    private static async Task WaitForStopAsync(KafkaEventsHandler handler, CancellationTokenSource cts)
    {
        if (handler.ExecuteTask is not null)
        {
            await handler.ExecuteTask.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        }

        await handler.StopAsync(CancellationToken.None);
        cts.Token.IsCancellationRequested.Should().BeTrue();
    }

    private sealed record TestKafkaEvent(string Value) : IRequest;
}
