namespace InboxHero.JourneyService.Tests.Execution;

public sealed class JourneyEnrollmentRunnerTests
{
    [Fact]
    public async Task TryEnrollAndRun_PassThroughConditionToEmail_ThenEmailSentAdvancesToDelayAndCompletes()
    {
        var dbName = Guid.NewGuid().ToString();
        var options = new DbContextOptionsBuilder<JourneyDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        await using var db = new JourneyDbContext(options);

        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var contact = new ContactSearchDocument
        {
            TenantId = tenantId,
            Id = Guid.NewGuid(),
            Email = "vip@acme.com",
            Company = "Acme"
        };

        var graph = new JourneyGraphDefinition([
            new JourneyNodeDefinition("t1", JourneyNodeType.Trigger, NextNodeId: "c1", TriggerType: JourneyTriggerType.ContactCreated),
            new JourneyNodeDefinition(
                "c1",
                JourneyNodeType.Condition,
                ConditionKind: JourneyConditionKind.SegmentOrAttribute,
                Criteria: new SegmentCriteria("company", "Acme", SegmentCriteriaOperation.Equals),
                TrueNodeId: "e1"),
            new JourneyNodeDefinition("e1", JourneyNodeType.SendEmail, NextNodeId: "d1", CampaignId: campaignId),
            new JourneyNodeDefinition("d1", JourneyNodeType.Delay, DurationValue: 1, DurationUnit: DelayDurationUnit.Seconds)
        ]);

        var graphJson = JsonSerializer.Serialize(graph, JourneyServiceJsonContext.Default.JourneyGraphDefinition);
        var journey = new Journey(tenantId, "VIP Flow", null, ReEnrollmentPolicy.OnceEver, graphJson);
        var version = journey.Publish(graph, graphJson);
        db.Journeys.Add(journey);
        db.JourneyVersions.Add(version);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var externalClients = Substitute.For<IJourneyExternalClients>();
        var dispatcher = Substitute.For<IJourneyEmailBatchDispatcher>();
        dispatcher.QueueEmailBatchAsync(
                Arg.Any<JourneyDbContext>(), tenantId, journey.Id, campaignId,
                Arg.Any<IReadOnlyList<JourneyBatchContactItem>>(), Arg.Any<CancellationToken>())
            .Returns(Guid.CreateVersion7());

        var metrics = CreateMetrics();
        var broadcaster = Substitute.For<IJourneyMetricsBroadcaster>();
        var snapshotBuilder = new JourneyMetricsSnapshotBuilder(db);
        var runner = new JourneyEnrollmentRunner(
            db, externalClients, dispatcher, snapshotBuilder, broadcaster, metrics,
            NullLogger<JourneyEnrollmentRunner>.Instance);

        var enrollment = await runner.TryEnrollAndRunAsync(journey, version, contact, TestContext.Current.CancellationToken);
        enrollment.Should().NotBeNull();
        enrollment.Status.Should().Be(JourneyEnrollmentStatus.AwaitingEmailDispatch);
        enrollment.CurrentNodeId.Should().Be("e1");

        // OnceEver prevents duplicate enrollment
        var duplicate = await runner.TryEnrollAndRunAsync(journey, version, contact, TestContext.Current.CancellationToken);
        duplicate.Should().BeNull();

        // Simulate EmailSentEvent advancing to Delay node
        await runner.HandleEmailSentAsync(tenantId, campaignId, contact.Id, enrollment.Id, TestContext.Current.CancellationToken);
        var afterSend = await db.JourneyEnrollments.SingleAsync(TestContext.Current.CancellationToken);
        afterSend.Status.Should().Be(JourneyEnrollmentStatus.Waiting);
        afterSend.CurrentNodeId.Should().Be("d1");

        // Advance past Delay node -> Completed
        await runner.ProcessDueEnrollmentAsync(afterSend, TestContext.Current.CancellationToken);
        var completed = await db.JourneyEnrollments.SingleAsync(TestContext.Current.CancellationToken);
        completed.Status.Should().Be(JourneyEnrollmentStatus.Completed);

        var metricsSnapshot = await snapshotBuilder.BuildAsync(tenantId, journey.Id, TestContext.Current.CancellationToken);
        metricsSnapshot.CompletedCount.Should().Be(1);
        metricsSnapshot.Nodes.Should().Contain(n => n.NodeId == "c1" && n.ConditionTrue == 1);
    }

    [Fact]
    public async Task ReconcileAwaitingEmailDispatch_WhenAnalyticsConfirmsDelivery_AdvancesEnrollment()
    {
        var options = new DbContextOptionsBuilder<JourneyDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new JourneyDbContext(options);

        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();

        var graph = new JourneyGraphDefinition([
            new JourneyNodeDefinition("t1", JourneyNodeType.Trigger, NextNodeId: "e1", TriggerType: JourneyTriggerType.ContactCreated),
            new JourneyNodeDefinition("e1", JourneyNodeType.SendEmail, CampaignId: campaignId)
        ]);
        var graphJson = JsonSerializer.Serialize(graph, JourneyServiceJsonContext.Default.JourneyGraphDefinition);
        var journey = new Journey(tenantId, "Reconcile Flow", null, ReEnrollmentPolicy.OnceEver, graphJson);
        var version = journey.Publish(graph, graphJson);

        var enrollment = new JourneyEnrollment(tenantId, journey.Id, version.Id, 1, contactId, 1, "e1", DateTime.UtcNow.AddMinutes(-20));
        enrollment.EnterAwaitingEmailDispatch("e1", Guid.CreateVersion7(), DateTime.UtcNow.AddMinutes(-5));

        db.Journeys.Add(journey);
        db.JourneyVersions.Add(version);
        db.JourneyEnrollments.Add(enrollment);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var externalClients = Substitute.For<IJourneyExternalClients>();
        externalClients.CheckContactsEngagementAsync(
                tenantId, campaignId, Arg.Any<IReadOnlyList<Guid>>(), EngagementCheckType.EmailSent, null, Arg.Any<CancellationToken>())
            .Returns(new HashSet<Guid> { contactId });

        var metrics = CreateMetrics();
        var runner = new JourneyEnrollmentRunner(
            db, externalClients, Substitute.For<IJourneyEmailBatchDispatcher>(),
            new JourneyMetricsSnapshotBuilder(db), Substitute.For<IJourneyMetricsBroadcaster>(),
            metrics, NullLogger<JourneyEnrollmentRunner>.Instance);

        await runner.ProcessDueEnrollmentAsync(enrollment, TestContext.Current.CancellationToken);

        var updated = await db.JourneyEnrollments.SingleAsync(TestContext.Current.CancellationToken);
        updated.Status.Should().Be(JourneyEnrollmentStatus.Completed);
    }

    [Fact]
    public async Task JourneyWakeWorker_ReclaimsExpiredProcessingLease()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddDbContext<JourneyDbContext>(o => o.UseInMemoryDatabase(dbName));
        var runner = Substitute.For<IJourneyEnrollmentRunner>();
        services.AddSingleton(runner);
        var sp = services.BuildServiceProvider();

        using (var seedScope = sp.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<JourneyDbContext>();
            var orphaned = new JourneyEnrollment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, Guid.NewGuid(), 1, "d1", DateTime.UtcNow.AddMinutes(-10));
            orphaned.AcquireLease(DateTime.UtcNow.AddMinutes(-5), TimeSpan.FromMinutes(2));
            db.JourneyEnrollments.Add(orphaned);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var worker = new JourneyWakeWorker(
            sp.GetRequiredService<IServiceScopeFactory>(),
            CreateMetrics(),
            NullLogger<JourneyWakeWorker>.Instance,
            TimeSpan.FromSeconds(5),
            50);

        var claimed = await worker.ProcessDueBatchAsync(TestContext.Current.CancellationToken);

        claimed.Should().Be(1);
        await runner.Received(1).ProcessDueEnrollmentAsync(Arg.Any<JourneyEnrollment>(), Arg.Any<CancellationToken>());
    }

    private static JourneyMetrics CreateMetrics()
    {
        var factory = Substitute.For<IMeterFactory>();
        factory.Create(Arg.Any<MeterOptions>()).Returns(ci => new Meter(ci.Arg<MeterOptions>()));
        return new JourneyMetrics(factory);
    }
}
