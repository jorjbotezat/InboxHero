namespace InboxHero.Shared.Tests.Kafka;

public sealed class BatchKafkaConsumerBaseTests
{
    [Fact]
    public void SeekToBatchStart_MultiplePartitions_SeeksEachPartitionToEarliestOffset()
    {
        // Arrange
        var consumer = Substitute.For<IConsumer<string, string>>();
        var batch = new List<ConsumeResult<string, string>>
        {
            CreateConsumeResult(partition: 0, offset: 15),
            CreateConsumeResult(partition: 0, offset: 12),
            CreateConsumeResult(partition: 0, offset: 18),
            CreateConsumeResult(partition: 1, offset: 7),
            CreateConsumeResult(partition: 1, offset: 5),
            CreateConsumeResult(partition: 1, offset: 9)
        };

        // Act
        TestBatchKafkaConsumer.InvokeSeekToBatchStart(consumer, batch);

        // Assert
        consumer.Received(1).Seek(new TopicPartitionOffset(new TopicPartition("test-topic", 0), 12));
        consumer.Received(1).Seek(new TopicPartitionOffset(new TopicPartition("test-topic", 1), 5));
        consumer.Received(2).Seek(Arg.Any<TopicPartitionOffset>());
    }

    [Fact]
    public async Task ExecuteAsync_WhenProcessBatchThrowsTransientException_SeeksToBatchStartAndContinues()
    {
        // Arrange
        var consumer = Substitute.For<IConsumer<string, string>>();
        using var cts = new CancellationTokenSource();
        var record = CreateConsumeResult(partition: 0, offset: 10);

        var consumeCalls = 0;
        consumer.Consume(Arg.Any<TimeSpan>()).Returns(_ =>
        {
            consumeCalls++;
            return consumeCalls switch
            {
                1 => record,
                2 => null,
                3 => record,
                _ => null
            };
        });

        var batchAttempts = 0;
        var batchConsumer = new TestBatchKafkaConsumer(
            consumer,
            (_, _, _) =>
            {
                batchAttempts++;
                if (batchAttempts == 1)
                {
                    throw new InvalidOperationException("Transient batch error");
                }

                cts.Cancel();
                return Task.CompletedTask;
            });

        // Act
        await batchConsumer.StartAsync(cts.Token);
        await WaitForStopAsync(batchConsumer, cts);

        // Assert
        batchAttempts.Should().Be(2);
        consumer.Received(1).Seek(new TopicPartitionOffset(new TopicPartition("test-topic", 0), 10));
    }

    [Fact]
    public async Task ExecuteAsync_WhenSeekToBatchStartThrowsKafkaException_ContinuesWithoutCrashing()
    {
        // Arrange
        var consumer = Substitute.For<IConsumer<string, string>>();
        using var cts = new CancellationTokenSource();
        var record = CreateConsumeResult(partition: 0, offset: 25);

        consumer.When(c => c.Seek(Arg.Any<TopicPartitionOffset>()))
            .Do(_ => throw new KafkaException(new Error(ErrorCode.Local_State, "Rebalance")));

        var consumeCalls = 0;
        consumer.Consume(Arg.Any<TimeSpan>()).Returns(_ =>
        {
            consumeCalls++;
            return consumeCalls switch
            {
                1 => record,
                2 => null,
                3 => record,
                _ => null
            };
        });

        var batchAttempts = 0;
        var batchConsumer = new TestBatchKafkaConsumer(
            consumer,
            (_, _, _) =>
            {
                batchAttempts++;
                if (batchAttempts == 1)
                {
                    throw new InvalidOperationException("Transient batch error");
                }

                cts.Cancel();
                return Task.CompletedTask;
            });

        // Act
        await batchConsumer.StartAsync(cts.Token);
        await WaitForStopAsync(batchConsumer, cts);

        // Assert
        batchAttempts.Should().Be(2);
        consumer.Received(1).Seek(new TopicPartitionOffset(new TopicPartition("test-topic", 0), 25));
    }

    private static ConsumeResult<string, string> CreateConsumeResult(int partition, long offset) =>
        new()
        {
            TopicPartitionOffset = new TopicPartitionOffset(new TopicPartition("test-topic", partition), offset),
            Message = new Message<string, string> { Key = $"k-{offset}", Value = "{}" }
        };

    private static async Task WaitForStopAsync(TestBatchKafkaConsumer consumer, CancellationTokenSource cts)
    {
        if (consumer.ExecuteTask is not null)
        {
            await consumer.ExecuteTask.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        }

        await consumer.StopAsync(CancellationToken.None);
        cts.Token.IsCancellationRequested.Should().BeTrue();
    }

    private sealed class TestBatchKafkaConsumer(
        IConsumer<string, string> consumer,
        Func<IConsumer<string, string>, List<ConsumeResult<string, string>>, CancellationToken, Task> handler)
        : BatchKafkaConsumerBase(
            "localhost:9092",
            "test-group",
            "test-topic",
            NullLogger<TestBatchKafkaConsumer>.Instance,
            consumer: consumer)
    {
        public static void InvokeSeekToBatchStart(
            IConsumer<string, string> kafkaConsumer,
            List<ConsumeResult<string, string>> batch) =>
            SeekToBatchStart(kafkaConsumer, batch);

        public override Task ProcessBatchAsync(
            IConsumer<string, string> consumer,
            List<ConsumeResult<string, string>> batch,
            CancellationToken ct) =>
            handler(consumer, batch, ct);
    }
}
