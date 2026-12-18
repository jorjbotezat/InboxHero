namespace InboxHero.EngagementProjectionService.Tests;

public sealed class BatchEngagementProjectionConsumerTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task ProcessBatchAsync_CommitsOffsets_WhenBatchIsProcessed()
    {
        // Arrange
        var esClient = CreateSuccessfulEsClient();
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
        await batchConsumer.ProcessBatchAsync(consumerMock, batch, TestContext.Current.CancellationToken);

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
        var esClient = CreateSuccessfulEsClient();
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
        var esClient = CreateSuccessfulEsClient();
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

    [Fact]
    public async Task ProcessBatchAsync_UpdateResponseInvalid_RetriesAndThrowsWithoutCommittingOffsets()
    {
        // Arrange
        var esClient = CreateSuccessfulEsClient();
        var invalidUpdate = CreateUpdateResponse(isValid: false);
        esClient.UpdateAsync(
                Arg.Any<IndexName>(),
                Arg.Any<Id>(),
                Arg.Any<Action<UpdateRequestDescriptor<object, object>>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(invalidUpdate));

        var consumerMock = Substitute.For<IConsumer<string, string>>();
        var dlqProducerMock = Substitute.For<IProducer<string, string>>();
        var batchConsumer = CreateConsumer(esClient, consumerMock, dlqProducerMock);

        var evt = new AnalyticsEventIngested(
            "open-fail-1",
            AnalyticsEventType.EmailOpened,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            null, null, null, null);
        var batch = new List<ConsumeResult<string, string>>
        {
            CreateConsumeResult(nameof(AnalyticsEventIngested), evt, offset: 50)
        };

        // Act
        var act = () => batchConsumer.ProcessBatchAsync(consumerMock, batch, TestContext.Current.CancellationToken);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
        await esClient.Received(3).UpdateAsync(
            Arg.Is<IndexName>(idx => idx == ResourceNames.ElasticsearchIndex.ContactCampaignInteractions),
            Arg.Any<Id>(),
            Arg.Any<Action<UpdateRequestDescriptor<object, object>>>(),
            Arg.Any<CancellationToken>());
        consumerMock.DidNotReceive().Commit(Arg.Any<IEnumerable<TopicPartitionOffset>>());
    }

    [Fact]
    public async Task ProcessBatchAsync_BulkResponseHasErrors_RetriesAndThrowsWithoutCommittingOffsets()
    {
        // Arrange
        var esClient = CreateSuccessfulEsClient();
        var bulkWithErrors = CreateBulkResponse(isValid: true, hasErrors: true);
        esClient.BulkAsync(
                Arg.Any<Action<BulkRequestDescriptor>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(bulkWithErrors));

        var consumerMock = Substitute.For<IConsumer<string, string>>();
        var batchConsumer = CreateConsumer(esClient, consumerMock);

        var evt = new AnalyticsEventIngested(
            "click-fail-1",
            AnalyticsEventType.LinkClicked,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            Guid.NewGuid(),
            "https://example.com",
            null,
            null);
        var batch = new List<ConsumeResult<string, string>>
        {
            CreateConsumeResult(nameof(AnalyticsEventIngested), evt, offset: 60)
        };

        // Act
        var act = () => batchConsumer.ProcessBatchAsync(consumerMock, batch, TestContext.Current.CancellationToken);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
        await esClient.Received(3).BulkAsync(
            Arg.Any<Action<BulkRequestDescriptor>>(),
            Arg.Any<CancellationToken>());
        consumerMock.DidNotReceive().Commit(Arg.Any<IEnumerable<TopicPartitionOffset>>());
    }

    [Fact]
    public async Task ProcessBatchAsync_TransientUpdateFailureSucceedsOnRetry_CommitsOffsets()
    {
        // Arrange
        var esClient = CreateSuccessfulEsClient();
        var invalidUpdate = CreateUpdateResponse(isValid: false);
        var validUpdate = CreateUpdateResponse(isValid: true);
        var attempts = 0;

        esClient.UpdateAsync(
                Arg.Is<IndexName>(idx => idx == ResourceNames.ElasticsearchIndex.ContactCampaignInteractions),
                Arg.Any<Id>(),
                Arg.Any<Action<UpdateRequestDescriptor<object, object>>>(),
                Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                attempts++;
                return Task.FromResult(attempts == 1 ? invalidUpdate : validUpdate);
            });

        var consumerMock = Substitute.For<IConsumer<string, string>>();
        var batchConsumer = CreateConsumer(esClient, consumerMock);

        var evt = new AnalyticsEventIngested(
            "open-retry-1",
            AnalyticsEventType.EmailOpened,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            null, null, null, null);
        var batch = new List<ConsumeResult<string, string>>
        {
            CreateConsumeResult(nameof(AnalyticsEventIngested), evt, offset: 70)
        };

        // Act
        await batchConsumer.ProcessBatchAsync(consumerMock, batch, TestContext.Current.CancellationToken);

        // Assert
        attempts.Should().Be(2);
        consumerMock.Received(1).Commit(Arg.Is<IEnumerable<TopicPartitionOffset>>(offsets =>
            offsets.Single().Offset.Value == 71));
    }

    [Fact]
    public async Task ProcessBatchAsync_MultiRecordBatchWithPoisonRecord_IsolatesPoisonToDlqAndCommits()
    {
        // Arrange
        var esClient = CreateSuccessfulEsClient();
        var invalidUpdate = CreateUpdateResponse(isValid: false);
        var validUpdate = CreateUpdateResponse(isValid: true);

        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var goodContactId = Guid.NewGuid();
        var badContactId = Guid.NewGuid();
        var badDocId = $"{tenantId:N}:{badContactId:N}:{campaignId:N}";

        esClient.UpdateAsync(
                Arg.Is<IndexName>(idx => idx == ResourceNames.ElasticsearchIndex.ContactCampaignInteractions),
                Arg.Any<Id>(),
                Arg.Any<Action<UpdateRequestDescriptor<object, object>>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var docId = call.ArgAt<Id>(1).ToString();
                return Task.FromResult(docId == badDocId ? invalidUpdate : validUpdate);
            });

        var consumerMock = Substitute.For<IConsumer<string, string>>();
        var dlqProducerMock = Substitute.For<IProducer<string, string>>();
        var batchConsumer = CreateConsumer(esClient, consumerMock, dlqProducerMock);

        var goodEvent = new AnalyticsEventIngested("open-good", AnalyticsEventType.EmailOpened, campaignId, goodContactId, tenantId, DateTimeOffset.UtcNow, null, null, null, null);
        var badEvent = new AnalyticsEventIngested("open-bad", AnalyticsEventType.EmailOpened, campaignId, badContactId, tenantId, DateTimeOffset.UtcNow, null, null, null, null);
        var batch = new List<ConsumeResult<string, string>>
        {
            CreateConsumeResult(nameof(AnalyticsEventIngested), goodEvent, offset: 80),
            CreateConsumeResult(nameof(AnalyticsEventIngested), badEvent, offset: 81)
        };

        // Act
        await batchConsumer.ProcessBatchAsync(consumerMock, batch, TestContext.Current.CancellationToken);

        // Assert
        await dlqProducerMock.Received(1).ProduceAsync(
            "test-topic-dlq",
            Arg.Is<Message<string, string>>(m => m.Value.Contains("open-bad")),
            Arg.Any<CancellationToken>());
        consumerMock.Received(1).Commit(Arg.Is<IEnumerable<TopicPartitionOffset>>(offsets =>
            offsets.Single().Offset.Value == 82));
    }

    [Fact]
    public async Task ProcessBatchAsync_MultiRecordBatchClusterOutage_RethrowsWithoutDlqOrCommit()
    {
        // Arrange
        var esClient = CreateSuccessfulEsClient();
        var invalidUpdate = CreateUpdateResponse(isValid: false);
        esClient.UpdateAsync(
                Arg.Any<IndexName>(),
                Arg.Any<Id>(),
                Arg.Any<Action<UpdateRequestDescriptor<object, object>>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(invalidUpdate));

        var consumerMock = Substitute.For<IConsumer<string, string>>();
        var dlqProducerMock = Substitute.For<IProducer<string, string>>();
        var batchConsumer = CreateConsumer(esClient, consumerMock, dlqProducerMock);

        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var batch = new List<ConsumeResult<string, string>>
        {
            CreateConsumeResult(nameof(AnalyticsEventIngested), new AnalyticsEventIngested("o1", AnalyticsEventType.EmailOpened, campaignId, Guid.NewGuid(), tenantId, DateTimeOffset.UtcNow, null, null, null, null), offset: 90),
            CreateConsumeResult(nameof(AnalyticsEventIngested), new AnalyticsEventIngested("o2", AnalyticsEventType.EmailOpened, campaignId, Guid.NewGuid(), tenantId, DateTimeOffset.UtcNow, null, null, null, null), offset: 91)
        };

        // Act
        var act = () => batchConsumer.ProcessBatchAsync(consumerMock, batch, TestContext.Current.CancellationToken);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
        await dlqProducerMock.DidNotReceive().ProduceAsync(
            Arg.Any<string>(),
            Arg.Any<Message<string, string>>(),
            Arg.Any<CancellationToken>());
        consumerMock.DidNotReceive().Commit(Arg.Any<IEnumerable<TopicPartitionOffset>>());
    }

    private static ElasticsearchClient CreateSuccessfulEsClient()
    {
        var esClient = Substitute.For<ElasticsearchClient>();
        var validBulk = CreateBulkResponse(isValid: true, hasErrors: false);
        var validUpdate = CreateUpdateResponse(isValid: true);

        esClient.BulkAsync(
                Arg.Any<Action<BulkRequestDescriptor>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(validBulk));

        esClient.UpdateAsync(
                Arg.Any<IndexName>(),
                Arg.Any<Id>(),
                Arg.Any<Action<UpdateRequestDescriptor<object, object>>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(validUpdate));

        return esClient;
    }

    private static BulkResponse CreateBulkResponse(bool isValid, bool hasErrors)
    {
        var statusCode = isValid ? 200 : 503;
        var json = hasErrors
            ? """{"took":1,"errors":true,"items":[{"index":{"_index":"contact-link-clicks","_id":"1","status":400,"error":{"type":"mapper_parsing_exception","reason":"bad field"}}}]}"""
            : """{"took":1,"errors":false,"items":[]}""";
        var client = CreateInMemoryEsClient(json, statusCode);
        return client.Transport.Request<BulkResponse>(Elastic.Transport.HttpMethod.POST, "_bulk");
    }

    private static UpdateResponse<object> CreateUpdateResponse(bool isValid)
    {
        var statusCode = isValid ? 200 : 503;
        var json = isValid
            ? """{"_index":"campaign-engagements","_id":"1","result":"updated"}"""
            : """{"error":{"type":"es_rejected_execution_exception","reason":"rejected"},"status":503}""";
        var client = CreateInMemoryEsClient(json, statusCode);
        return client.Transport.Request<UpdateResponse<object>>(
            Elastic.Transport.HttpMethod.POST,
            "campaign-engagements/_update/1");
    }

    private static ElasticsearchClient CreateInMemoryEsClient(string json, int statusCode)
    {
        var headers = new Dictionary<string, IEnumerable<string>>
        {
            ["X-Elastic-Product"] = ["Elasticsearch"]
        };
        var invoker = new InMemoryRequestInvoker(
            Encoding.UTF8.GetBytes(json),
            statusCode,
            contentType: "application/vnd.elasticsearch+json; compatible-with=8",
            headers: headers);
        var settings = new ElasticsearchClientSettings(
            new SingleNodePool(new Uri("http://localhost:9200")),
            invoker);
        return new ElasticsearchClient(settings);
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
