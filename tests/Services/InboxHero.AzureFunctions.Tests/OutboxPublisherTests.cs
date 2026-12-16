namespace InboxHero.AzureFunctions.Tests;

public sealed class OutboxPublisherTests
{
    [Fact]
    public void PublishBatch_EmptyOrNullChanges_ReturnsEmptyWithoutProducing()
    {
        var producer = Substitute.For<IProducer<string, string>>();

        var resultEmpty = OutboxPublisher.PublishBatch([], "contact-events", producer, NullLogger.Instance, TestContext.Current.CancellationToken);
        var resultNull = OutboxPublisher.PublishBatch(null!, "contact-events", producer, NullLogger.Instance, TestContext.Current.CancellationToken);

        resultEmpty.Should().BeEmpty();
        resultNull.Should().BeEmpty();
        producer.DidNotReceiveWithAnyArgs().Flush(TestContext.Current.CancellationToken);
    }

    [Fact]
    public void PublishBatch_FiltersNonPublishableDocuments_AndMarksPublishedAsProcessedWithTtl()
    {
        var tenantId = Guid.NewGuid();
        var validDoc = new OutboxMessageDocument
        {
            Id = "doc-1",
            TenantId = tenantId,
            Type = "ContactCreatedDomainEvent",
            Payload = "{\"id\":\"123\"}",
            OccurredOn = DateTime.UtcNow,
            Processed = false
        };
        var alreadyProcessed = new OutboxMessageDocument
        {
            Id = "doc-2",
            TenantId = tenantId,
            Type = "ContactCreatedDomainEvent",
            Payload = "{}",
            Processed = true
        };
        var missingPayload = new OutboxMessageDocument
        {
            Id = "doc-3",
            TenantId = tenantId,
            Type = "ContactCreatedDomainEvent",
            Payload = "   ",
            Processed = false
        };

        Message<string, string>? producedMessage = null;
        var producer = Substitute.For<IProducer<string, string>>();
        producer.When(p => p.Produce(
                "contact-events",
                Arg.Any<Message<string, string>>(),
                Arg.Any<Action<DeliveryReport<string, string>>>()))
            .Do(call =>
            {
                producedMessage = call.Arg<Message<string, string>>();
                var callback = call.Arg<Action<DeliveryReport<string, string>>>();
                callback(new DeliveryReport<string, string> { Error = new Error(ErrorCode.NoError) });
            });

        var result = OutboxPublisher.PublishBatch(
            [validDoc, alreadyProcessed, missingPayload],
            "contact-events",
            producer,
            NullLogger.Instance,
            TestContext.Current.CancellationToken);

        result.Should().ContainSingle();
        result[0].Id.Should().Be("doc-1");
        result[0].Processed.Should().BeTrue();
        result[0].ProcessedOn.Should().NotBeNull();
        result[0].Error.Should().BeNull();
        result[0].TimeToLive.Should().Be(OutboxMessageDocument.DefaultTtlSeconds);

        producedMessage.Should().NotBeNull();
        producedMessage.Key.Should().Be($"{tenantId}:doc-1");
        var envelope = JsonSerializer.Deserialize<OutboxEnvelope>(producedMessage.Value);
        envelope.Should().NotBeNull();
        envelope.Type.Should().Be("ContactCreatedDomainEvent");
        envelope.TenantId.Should().Be(tenantId);

        producer.Received(1).Flush(TestContext.Current.CancellationToken);
    }

    [Fact]
    public void PublishBatch_DeliveryCallbackError_RecordsFailureAndIncrementsRetryCount()
    {
        var doc = new OutboxMessageDocument
        {
            Id = "doc-fail",
            TenantId = Guid.NewGuid(),
            Type = "SegmentCreatedDomainEvent",
            Payload = "{}",
            OccurredOn = DateTime.UtcNow,
            Processed = false,
            RetryCount = 1
        };

        var producer = Substitute.For<IProducer<string, string>>();
        producer.When(p => p.Produce(
                "segment-events",
                Arg.Any<Message<string, string>>(),
                Arg.Any<Action<DeliveryReport<string, string>>>()))
            .Do(call =>
            {
                var callback = call.Arg<Action<DeliveryReport<string, string>>>();
                callback(new DeliveryReport<string, string>
                {
                    Error = new Error(ErrorCode.BrokerNotAvailable, "Broker unavailable")
                });
            });

        var result = OutboxPublisher.PublishBatch(
            [doc],
            "segment-events",
            producer,
            NullLogger.Instance,
            TestContext.Current.CancellationToken);

        result.Should().ContainSingle();
        result[0].Processed.Should().BeFalse();
        result[0].Error.Should().Be("Broker unavailable");
        result[0].RetryCount.Should().Be(2);
        result[0].TimeToLive.Should().BeNull();
    }

    [Fact]
    public void PublishBatch_ProduceException_RecordsFailureAndContinues()
    {
        var doc = new OutboxMessageDocument
        {
            Id = "doc-ex",
            TenantId = Guid.NewGuid(),
            Type = "ContactUpdatedDomainEvent",
            Payload = "{}",
            OccurredOn = DateTime.UtcNow,
            Processed = false
        };

        var producer = Substitute.For<IProducer<string, string>>();
        producer.When(p => p.Produce(
                "contact-events",
                Arg.Any<Message<string, string>>(),
                Arg.Any<Action<DeliveryReport<string, string>>>()))
            .Do(_ => throw new ProduceException<string, string>(
                new Error(ErrorCode.Local_QueueFull, "Local queue full"),
                new DeliveryResult<string, string>()));

        var result = OutboxPublisher.PublishBatch(
            [doc],
            "contact-events",
            producer,
            NullLogger.Instance,
            TestContext.Current.CancellationToken);

        result.Should().ContainSingle();
        result[0].Processed.Should().BeFalse();
        result[0].Error.Should().Be("Local queue full");
        result[0].RetryCount.Should().Be(1);
    }

    [Fact]
    public async Task PublishContactsAndSegmentFunctions_DelegateToOutboxPublisher()
    {
        var producer = Substitute.For<IProducer<string, string>>();
        var contactFn = new PublishContactsEvents(producer, NullLogger<PublishContactsEvents>.Instance);
        var segmentFn = new PublishSegmentEvents(producer, NullLogger<PublishSegmentEvents>.Instance);

        var contactResult = await contactFn.RunAsync([], TestContext.Current.CancellationToken);
        var segmentResult = await segmentFn.RunAsync([], TestContext.Current.CancellationToken);

        contactResult.Should().BeEmpty();
        segmentResult.Should().BeEmpty();
    }
}
