namespace InboxHero.JourneyService.Tests.EventHandlers;

public sealed class JourneyTriggerHandlersTests
{
    [Fact]
    public async Task ContactCreatedUpdatedAndAnalyticsHandlers_EvaluateAndEnrollMatchingContacts()
    {
        var options = new DbContextOptionsBuilder<JourneyDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new JourneyDbContext(options);

        var tenantId = Guid.NewGuid();
        var segmentId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();

        var createdGraph = new JourneyGraphDefinition([
            new JourneyNodeDefinition("t1", JourneyNodeType.Trigger, TriggerType: JourneyTriggerType.ContactCreated)
        ]);
        var segGraph = new JourneyGraphDefinition([
            new JourneyNodeDefinition("t1", JourneyNodeType.Trigger, TriggerType: JourneyTriggerType.SegmentMatched, SegmentId: segmentId)
        ]);

        var j1 = new Journey(tenantId, "Welcome", null, ReEnrollmentPolicy.OnceEver,
            JsonSerializer.Serialize(createdGraph, JourneyServiceJsonContext.Default.JourneyGraphDefinition));
        var v1 = j1.Publish(createdGraph, j1.DraftDefinitionJson);

        var j2 = new Journey(tenantId, "Behavioral Segment", null, ReEnrollmentPolicy.OnceEver,
            JsonSerializer.Serialize(segGraph, JourneyServiceJsonContext.Default.JourneyGraphDefinition));
        var v2 = j2.Publish(segGraph, j2.DraftDefinitionJson);

        db.Journeys.AddRange(j1, j2);
        db.JourneyVersions.AddRange(v1, v2);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var externalClients = Substitute.For<IJourneyExternalClients>();
        var behavioralCriteria = new SegmentCriteria(
            segmentOperation: SegmentLogicalOperation.And,
            subCriteria:
            [
                new SegmentCriteria("company", "Acme", SegmentCriteriaOperation.Equals),
                new SegmentCriteria("engagement", campaignId.ToString(), SegmentCriteriaOperation.HasOpenedCampaign)
            ]);
        externalClients.GetSegmentCriteriaAsync(tenantId, segmentId, Arg.Any<CancellationToken>())
            .Returns(behavioralCriteria);
        externalClients.CheckContactsEngagementAsync(
                tenantId, campaignId, Arg.Any<IReadOnlyList<Guid>>(), EngagementCheckType.EmailOpened, null, Arg.Any<CancellationToken>())
            .Returns(new HashSet<Guid> { contactId });
        externalClients.GetContactsByIdsAsync(tenantId, Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, ContactSearchDocument>
            {
                [contactId] = new ContactSearchDocument { Id = contactId, TenantId = tenantId, Email = "a@acme.com", Company = "Acme" }
            });

        var runner = Substitute.For<IJourneyEnrollmentRunner>();
        var matcher = new SegmentTriggerMatcher(db, externalClients, runner, NullLogger<SegmentTriggerMatcher>.Instance);

        var createdHandler = new ContactCreatedDomainEventHandler(db, runner, matcher);
        await createdHandler.Handle(
            new ContactCreatedDomainEvent(tenantId, contactId, "a@acme.com", "A", "B", null, "Acme", null, null, DateTime.UtcNow, null, DateTime.UtcNow),
            TestContext.Current.CancellationToken);

        var updatedHandler = new ContactUpdatedDomainEventHandler(matcher);
        await updatedHandler.Handle(
            new ContactUpdatedDomainEvent(tenantId, contactId, "a@acme.com", "A", "B", null, "Acme", null, null, DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow),
            TestContext.Current.CancellationToken);

        var analyticsHandler = new AnalyticsEventIngestedHandler(externalClients, matcher);
        await analyticsHandler.Handle(
            new AnalyticsEventIngested("e1", AnalyticsEventType.EmailOpened, campaignId, contactId, tenantId, DateTimeOffset.UtcNow, null, null, null, null),
            TestContext.Current.CancellationToken);

        await runner.Received(1).TryEnrollAndRunAsync(
            Arg.Is<Journey>(j => j.Id == j1.Id), Arg.Any<JourneyVersion>(), Arg.Any<ContactSearchDocument>(), Arg.Any<CancellationToken>());
        await runner.Received(3).TryEnrollAndRunAsync(
            Arg.Is<Journey>(j => j.Id == j2.Id), Arg.Any<JourneyVersion>(), Arg.Any<ContactSearchDocument>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CampaignCompletedDomainEventHandler_StreamsDeliveredContactsAndEnrolls()
    {
        var options = new DbContextOptionsBuilder<JourneyDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new JourneyDbContext(options);

        var tenantId = Guid.NewGuid();
        var broadcastId = Guid.NewGuid();
        var contactId = Guid.NewGuid();

        var graph = new JourneyGraphDefinition([
            new JourneyNodeDefinition("t1", JourneyNodeType.Trigger, TriggerType: JourneyTriggerType.CampaignCompleted, CampaignId: broadcastId)
        ]);
        var j = new Journey(tenantId, "Follow-up", null, ReEnrollmentPolicy.OnceEver,
            JsonSerializer.Serialize(graph, JourneyServiceJsonContext.Default.JourneyGraphDefinition));
        var v = j.Publish(graph, j.DraftDefinitionJson);
        db.Journeys.Add(j);
        db.JourneyVersions.Add(v);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var externalClients = Substitute.For<IJourneyExternalClients>();
        externalClients.StreamDeliveredCampaignContactsAsync(tenantId, broadcastId, Arg.Any<CancellationToken>())
            .Returns(ToAsyncEnumerable([contactId]));
        externalClients.GetContactsByIdsAsync(tenantId, Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, ContactSearchDocument>
            {
                [contactId] = new ContactSearchDocument { Id = contactId, TenantId = tenantId, Email = "a@acme.com" }
            });

        var runner = Substitute.For<IJourneyEnrollmentRunner>();
        var handler = new CampaignCompletedDomainEventHandler(
            db, externalClients, runner, NullLogger<CampaignCompletedDomainEventHandler>.Instance);

        await handler.Handle(new CampaignCompletedDomainEvent(broadcastId, tenantId, 1, 1, 0), TestContext.Current.CancellationToken);

        await runner.Received(1).TryEnrollAndRunAsync(
            Arg.Is<Journey>(x => x.Id == j.Id), Arg.Any<JourneyVersion>(), Arg.Any<ContactSearchDocument>(), Arg.Any<CancellationToken>());
    }

    private static async IAsyncEnumerable<T> ToAsyncEnumerable<T>(IEnumerable<T> items)
    {
        foreach (var item in items)
        {
            yield return item;
            await Task.Yield();
        }
    }
}
