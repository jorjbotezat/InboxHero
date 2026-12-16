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
        var batchConsumer = CreateConsumer(esClient, consumerMock);

        var evt = new AnalyticsEventIngested(
            "id-1",
            AnalyticsEventType.EmailOpened,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            null, null, null, null);

        var batch = new List<ConsumeResult<string, string>>
        {
            CreateConsumeResult(nameof(AnalyticsEventIngested), evt, offset: 42)
        };

        // Act
        await batchConsumer.ProcessBatchAsync(consumerMock, batch, CancellationToken.None);

        // Assert
        consumerMock.Received(1).Commit(Arg.Is<IEnumerable<TopicPartitionOffset>>(offsets =>
            offsets.Single().Topic == "test-topic" &&
            offsets.Single().Partition.Value == 0 &&
            offsets.Single().Offset.Value == 43));
    }

    [Fact]
    public async Task ProcessBatchAsync_ProjectsSentFailedOpenedAndClickedEvents_UsingHyphenatedContactIds()
    {
        // Arrange
        var esClient = Substitute.For<ElasticsearchClient>();
        var consumerMock = Substitute.For<IConsumer<string, string>>();
        var batchConsumer = CreateConsumer(esClient, consumerMock);

        var campaignId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var linkId = Guid.NewGuid();
        var sentContactId = Guid.NewGuid();
        var failedContactId = Guid.NewGuid();
        var openerContactId = Guid.NewGuid();
        var clickerContactId = Guid.NewGuid();

        var capturedUpdates = CaptureCampaignEngagementUpdates(esClient);

        var batch = new List<ConsumeResult<string, string>>
        {
            CreateConsumeResult(
                nameof(EmailSentEvent),
                new EmailSentEvent(campaignId, tenantId, sentContactId, DateTime.UtcNow),
                offset: 1),
            CreateConsumeResult(
                nameof(EmailFailedEvent),
                new EmailFailedEvent(campaignId, tenantId, failedContactId, "Bounce", DateTime.UtcNow),
                offset: 2),
            CreateConsumeResult(
                nameof(AnalyticsEventIngested),
                new AnalyticsEventIngested("open-1", AnalyticsEventType.EmailOpened, campaignId, openerContactId, tenantId, DateTimeOffset.UtcNow, null, null, null, null),
                offset: 3),
            CreateConsumeResult(
                nameof(AnalyticsEventIngested),
                new AnalyticsEventIngested("click-1", AnalyticsEventType.LinkClicked, campaignId, clickerContactId, tenantId, DateTimeOffset.UtcNow, linkId, "https://example.com", null, null),
                offset: 4)
        };

        // Act
        await batchConsumer.ProcessBatchAsync(consumerMock, batch, CancellationToken.None);

        // Assert
        var expectedCampaignDocId = campaignId.ToString("N");
        var expectedLinkDocId = $"{campaignId:N}:{linkId:N}";

        capturedUpdates.Keys.Should().BeEquivalentTo(expectedCampaignDocId, expectedLinkDocId);

        using var campaignDoc = capturedUpdates[expectedCampaignDocId];
        var campaignUpsert = campaignDoc.RootElement.GetProperty("upsert");
        campaignUpsert.GetProperty("sentIds").EnumerateArray().Select(e => e.GetString()).Should().Equal(sentContactId.ToString("D"));
        campaignUpsert.GetProperty("failedIds").EnumerateArray().Select(e => e.GetString()).Should().Equal(failedContactId.ToString("D"));
        campaignUpsert.GetProperty("openerIds").EnumerateArray().Select(e => e.GetString()).Should().Equal(openerContactId.ToString("D"));
        campaignUpsert.GetProperty("clickerIds").EnumerateArray().Select(e => e.GetString()).Should().Equal(clickerContactId.ToString("D"));

        using var linkDoc = capturedUpdates[expectedLinkDocId];
        var linkUpsert = linkDoc.RootElement.GetProperty("upsert");
        linkUpsert.GetProperty("sentIds").EnumerateArray().Should().BeEmpty();
        linkUpsert.GetProperty("failedIds").EnumerateArray().Should().BeEmpty();
        linkUpsert.GetProperty("openerIds").EnumerateArray().Should().BeEmpty();
        linkUpsert.GetProperty("clickerIds").EnumerateArray().Select(e => e.GetString()).Should().Equal(clickerContactId.ToString("D"));
    }

    [Fact]
    public async Task ProcessBatchAsync_LinkClickedWithoutLinkId_DoesNotCreatePerLinkDocument()
    {
        // Arrange
        var esClient = Substitute.For<ElasticsearchClient>();
        var consumerMock = Substitute.For<IConsumer<string, string>>();
        var batchConsumer = CreateConsumer(esClient, consumerMock);

        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var capturedUpdates = CaptureCampaignEngagementUpdates(esClient);

        var batch = new List<ConsumeResult<string, string>>
        {
            CreateConsumeResult(
                nameof(AnalyticsEventIngested),
                new AnalyticsEventIngested("click-1", AnalyticsEventType.LinkClicked, campaignId, contactId, Guid.NewGuid(), DateTimeOffset.UtcNow, null, "https://example.com", null, null),
                offset: 10)
        };

        // Act
        await batchConsumer.ProcessBatchAsync(consumerMock, batch, CancellationToken.None);

        // Assert
        capturedUpdates.Keys.Should().Equal(campaignId.ToString("N"));
        using var doc = capturedUpdates[campaignId.ToString("N")];
        doc.RootElement.GetProperty("upsert").GetProperty("clickerIds")
            .EnumerateArray().Select(e => e.GetString()).Should().Equal(contactId.ToString("D"));
    }

    [Fact]
    public async Task ProcessBatchAsync_MalformedEnvelope_PublishesToDlqTopicAndCommitsOffsets()
    {
        // Arrange
        var esClient = Substitute.For<ElasticsearchClient>();
        var consumerMock = Substitute.For<IConsumer<string, string>>();
        var dlqProducerMock = Substitute.For<IProducer<string, string>>();
        var batchConsumer = CreateConsumer(esClient, consumerMock, dlqProducerMock);

        var poisonRecord = new ConsumeResult<string, string>
        {
            TopicPartitionOffset = new TopicPartitionOffset(new TopicPartition("test-topic", 0), 7),
            Message = new Message<string, string> { Key = "bad-key", Value = "{not-valid-json" }
        };

        // Act
        await batchConsumer.ProcessBatchAsync(consumerMock, [poisonRecord], TestContext.Current.CancellationToken);

        // Assert
        await dlqProducerMock.Received(1).ProduceAsync(
            "test-topic-dlq",
            Arg.Is<Message<string, string>>(m =>
                m.Key == "bad-key" &&
                m.Value == "{not-valid-json" &&
                m.Headers != null &&
                m.Headers.Any(h => h.Key == "x-original-topic") &&
                m.Headers.Any(h => h.Key == "x-exception")),
            Arg.Any<CancellationToken>());

        consumerMock.Received(1).Commit(Arg.Is<IEnumerable<TopicPartitionOffset>>(offsets =>
            offsets.Single().Topic == "test-topic" &&
            offsets.Single().Offset.Value == 8));
    }

    private static BatchEngagementProjectionConsumer CreateConsumer(
        ElasticsearchClient esClient,
        IConsumer<string, string> consumerMock,
        IProducer<string, string>? dlqProducerMock = null) =>
        new(
            "localhost:9092",
            "test-group",
            "test-topic",
            esClient,
            NullLogger<BatchEngagementProjectionConsumer>.Instance,
            dlqProducer: dlqProducerMock,
            consumer: consumerMock);

    private static ConsumeResult<string, string> CreateConsumeResult<T>(string typeName, T payload, long offset)
    {
        var envelope = new OutboxEnvelope
        {
            Id = Guid.NewGuid().ToString(),
            Type = typeName,
            Payload = JsonSerializer.Serialize(payload, JsonOptions)
        };

        return new ConsumeResult<string, string>
        {
            TopicPartitionOffset = new TopicPartitionOffset(new TopicPartition("test-topic", 0), offset),
            Message = new Message<string, string> { Value = JsonSerializer.Serialize(envelope, JsonOptions) }
        };
    }

    private static Dictionary<string, JsonDocument> CaptureCampaignEngagementUpdates(ElasticsearchClient esClient)
    {
        var captured = new Dictionary<string, JsonDocument>();
        var serializerClient = new ElasticsearchClient(new Uri("http://localhost:9200"));

        esClient.When(x => x.UpdateAsync(
                Arg.Is<IndexName>(idx => idx == ResourceNames.ElasticsearchIndex.CampaignEngagements),
                Arg.Any<Id>(),
                Arg.Any<Action<UpdateRequestDescriptor<object, object>>>(),
                Arg.Any<CancellationToken>()))
            .Do(call =>
            {
                var docId = call.ArgAt<Id>(1).ToString();
                var configure = call.ArgAt<Action<UpdateRequestDescriptor<object, object>>>(2);
                var descriptor = new UpdateRequestDescriptor<object, object>(
                    ResourceNames.ElasticsearchIndex.CampaignEngagements,
                    docId);
                configure(descriptor);
                UpdateRequest<object, object> request = descriptor;

                using var stream = new MemoryStream();
                serializerClient.RequestResponseSerializer.Serialize(request, stream);
                stream.Position = 0;
                captured[docId] = JsonDocument.Parse(stream);
            });

        return captured;
    }
}
