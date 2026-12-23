namespace InboxHero.JourneyService.Tests.Infrastructure;

public sealed class JourneyInfrastructureTests
{
    [Fact]
    public async Task GrpcJourneyExternalClients_AllMethods_MapRequestsAndResponses()
    {
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var segmentId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var linkId = Guid.NewGuid();

        var campaignClient = Substitute.For<JourneyCampaignsService.JourneyCampaignsServiceClient>();
        campaignClient.ActivateJourneyStepCampaignAsync(
                Arg.Any<JourneyStepCampaignActionRequest>(), Arg.Any<Metadata?>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(CreateUnaryCall(new JourneyStepCampaignResponse
            {
                CacheHtmlTemplateKey = "tpl",
                CacheMetadataKey = "meta",
                CacheLinksKey = "links"
            }));
        campaignClient.ArchiveJourneyStepCampaignAsync(
                Arg.Any<JourneyStepCampaignActionRequest>(), Arg.Any<Metadata?>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(CreateUnaryCall(new JourneyStepCampaignResponse()));

        var getSegmentClient = Substitute.For<GetSegmentService.GetSegmentServiceClient>();
        var criteriaJson = JsonSerializer.Serialize(
            new SegmentCriteria("company", "Acme", SegmentCriteriaOperation.Equals),
            SharedContractsJsonContext.Default.SegmentCriteria);
        getSegmentClient.GetSegmentAsync(
                Arg.Any<GetSegmentRequest>(), Arg.Any<Metadata?>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(CreateUnaryCall(new GetSegmentResponse { CriteriaJson = criteriaJson }));

        var doc = new ContactSearchDocument { Id = contactId, TenantId = tenantId, Email = "a@acme.com" };
        var docJson = JsonSerializer.Serialize(doc, SharedContractsJsonContext.Default.ContactSearchDocument);

        var listSegmentClient = Substitute.For<ListSegmentContactsService.ListSegmentContactsServiceClient>();
        listSegmentClient.StreamSegmentContacts(
                Arg.Any<StreamSegmentContactsRequest>(), Arg.Any<Metadata?>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(CreateServerStreamingCall([new ContactContent { Id = contactId.ToString(), ContentJson = docJson }]));

        var engagementClient = Substitute.For<JourneyEngagementService.JourneyEngagementServiceClient>();
        engagementClient.CheckContactsEngagementAsync(
                Arg.Any<CheckContactsEngagementRequest>(), Arg.Any<Metadata?>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(CreateUnaryCall(new CheckContactsEngagementResponse { MatchedContactIds = { contactId.ToString() } }));
        engagementClient.StreamDeliveredCampaignContacts(
                Arg.Any<StreamDeliveredCampaignContactsRequest>(), Arg.Any<Metadata?>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(CreateServerStreamingCall([new DeliveredCampaignContactItem { ContactId = contactId.ToString() }]));

        var contactLookupClient = Substitute.For<ContactLookupService.ContactLookupServiceClient>();
        contactLookupClient.GetContactsByIdsAsync(
                Arg.Any<GetContactsByIdsRequest>(), Arg.Any<Metadata?>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(CreateUnaryCall(new GetContactsByIdsResponse
            {
                Contacts = { new ContactLookupItem { ContactId = contactId.ToString(), ContactJson = docJson } }
            }));

        var clients = new GrpcJourneyExternalClients(
            campaignClient, getSegmentClient, listSegmentClient, engagementClient, contactLookupClient);

        var keys = await clients.ActivateJourneyStepCampaignAsync(tenantId, campaignId, TestContext.Current.CancellationToken);
        keys.CacheHtmlTemplateKey.Should().Be("tpl");
        await clients.ArchiveJourneyStepCampaignAsync(tenantId, campaignId, TestContext.Current.CancellationToken);

        var criteria = await clients.GetSegmentCriteriaAsync(tenantId, segmentId, TestContext.Current.CancellationToken);
        criteria!.Field.Should().Be("company");

        List<ContactSearchDocument> streamed = [];
        await foreach (var c in clients.StreamSegmentContactsAsync(tenantId, segmentId, TestContext.Current.CancellationToken))
        {
            streamed.Add(c);
        }

        streamed.Should().ContainSingle(c => c.Id == contactId);

        var matched = await clients.CheckContactsEngagementAsync(
            tenantId, campaignId, [contactId], EngagementCheckType.SpecificLinkClicked, linkId, TestContext.Current.CancellationToken);
        matched.Should().Contain(contactId);

        List<Guid> delivered = [];
        await foreach (var id in clients.StreamDeliveredCampaignContactsAsync(tenantId, campaignId, TestContext.Current.CancellationToken))
        {
            delivered.Add(id);
        }

        delivered.Should().ContainSingle().Which.Should().Be(contactId);

        var lookup = await clients.GetContactsByIdsAsync(tenantId, [contactId], TestContext.Current.CancellationToken);
        lookup.Should().ContainKey(contactId);
    }

    [Fact]
    public async Task RedisJourneyEmailBatchDispatcher_StagesBatchAndEnqueuesOutboxMessage()
    {
        var options = new DbContextOptionsBuilder<JourneyDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new JourneyDbContext(options);

        var redisDb = Substitute.For<IDatabase>();
        var redis = Substitute.For<IConnectionMultiplexer>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(redisDb);

        var factory = Substitute.For<IMeterFactory>();
        factory.Create(Arg.Any<MeterOptions>()).Returns(ci => new Meter(ci.Arg<MeterOptions>()));
        using var metrics = new JourneyMetrics(factory);

        var dispatcher = new RedisJourneyEmailBatchDispatcher(redis, metrics);
        var tenantId = Guid.NewGuid();
        var journeyId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var recipient = new JourneyBatchContactItem(
            new ContactSearchDocument { Id = Guid.NewGuid(), TenantId = tenantId, Email = "a@b.com" },
            Guid.NewGuid());

        var batchId = await dispatcher.QueueEmailBatchAsync(
            db, tenantId, journeyId, campaignId, [recipient], TestContext.Current.CancellationToken);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        batchId.Should().NotBeEmpty();
        var outbox = await db.OutboxMessages.SingleAsync(TestContext.Current.CancellationToken);
        outbox.Type.Should().Be(nameof(JourneyEmailBatchQueuedEvent));
        await redisDb.Received(1).HashSetAsync(Arg.Any<RedisKey>(), Arg.Any<HashEntry[]>(), Arg.Any<CommandFlags>());
    }

    [Fact]
    public async Task JourneyMetricsBroadcaster_PublishesSnapshotsToSubscribers()
    {
        using var broadcaster = new JourneyMetricsBroadcaster(NullLogger<JourneyMetricsBroadcaster>.Instance);
        var tenantId = Guid.NewGuid();
        var journeyId = Guid.NewGuid();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        var receivedTask = Task.Run(async () =>
        {
            await using var enumerator = broadcaster.SubscribeAsync(tenantId, journeyId, cts.Token).GetAsyncEnumerator(cts.Token);
            return await enumerator.MoveNextAsync() ? enumerator.Current : null;
        }, cts.Token);

        await Task.Delay(50, TestContext.Current.CancellationToken);
        var expected = new JourneyMetricsSnapshot(journeyId, 5, 2, 1, 2, 0, 0, [], DateTime.UtcNow);
        broadcaster.Publish(tenantId, journeyId, expected);

        var actual = await receivedTask;
        actual.Should().NotBeNull();
        actual.TotalEnrolled.Should().Be(5);
    }

    private static AsyncUnaryCall<T> CreateUnaryCall<T>(T response) =>
        new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });

    private static AsyncServerStreamingCall<T> CreateServerStreamingCall<T>(IReadOnlyList<T> items) =>
        new(new TestAsyncStreamReader<T>(items), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });

    private sealed class TestAsyncStreamReader<T>(IReadOnlyList<T> items) : IAsyncStreamReader<T>
    {
        private int _index = -1;
        public T Current => items[_index];
        public Task<bool> MoveNext(CancellationToken cancellationToken) => Task.FromResult(++_index < items.Count);
    }
}
