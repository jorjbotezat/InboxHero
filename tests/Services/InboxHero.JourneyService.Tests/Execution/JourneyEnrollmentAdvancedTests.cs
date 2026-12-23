namespace InboxHero.JourneyService.Tests.Execution;

public sealed class JourneyEnrollmentAdvancedTests
{
    [Fact]
    public async Task Runner_HandlesAllowAfterCompletion_EmailFailure_RetryFail_AndVersionDrain()
    {
        var options = new DbContextOptionsBuilder<JourneyDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new JourneyDbContext(options);

        var tenantId = Guid.NewGuid();
        var oldCampaignId = Guid.NewGuid();
        var newCampaignId = Guid.NewGuid();
        var contact = new ContactSearchDocument { Id = Guid.NewGuid(), TenantId = tenantId, Email = "u@acme.com" };

        var graphV1 = new JourneyGraphDefinition([
            new JourneyNodeDefinition("t1", JourneyNodeType.Trigger, NextNodeId: "e1", TriggerType: JourneyTriggerType.ContactCreated),
            new JourneyNodeDefinition("e1", JourneyNodeType.SendEmail, CampaignId: oldCampaignId)
        ]);
        var jsonV1 = JsonSerializer.Serialize(graphV1, JourneyServiceJsonContext.Default.JourneyGraphDefinition);
        var journey = new Journey(tenantId, "Drain Test", null, ReEnrollmentPolicy.AllowAfterCompletion, jsonV1);
        var v1 = journey.Publish(graphV1, jsonV1);

        var graphV2 = new JourneyGraphDefinition([
            new JourneyNodeDefinition("t1", JourneyNodeType.Trigger, NextNodeId: "e2", TriggerType: JourneyTriggerType.ContactCreated),
            new JourneyNodeDefinition("e2", JourneyNodeType.SendEmail, CampaignId: newCampaignId)
        ]);
        var jsonV2 = JsonSerializer.Serialize(graphV2, JourneyServiceJsonContext.Default.JourneyGraphDefinition);
        var v2 = journey.Publish(graphV2, jsonV2);

        db.Journeys.Add(journey);
        db.JourneyVersions.AddRange(v1, v2);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var externalClients = Substitute.For<IJourneyExternalClients>();
        externalClients.CheckContactsEngagementAsync(
                tenantId, oldCampaignId, Arg.Any<IReadOnlyList<Guid>>(), EngagementCheckType.EmailSent, null, Arg.Any<CancellationToken>())
            .Returns(new HashSet<Guid>());
        externalClients.GetContactsByIdsAsync(tenantId, Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, ContactSearchDocument> { [contact.Id] = contact });

        var dispatcher = Substitute.For<IJourneyEmailBatchDispatcher>();
        dispatcher.QueueEmailBatchAsync(
                Arg.Any<JourneyDbContext>(), tenantId, journey.Id, Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<JourneyBatchContactItem>>(), Arg.Any<CancellationToken>())
            .Returns(_ => Guid.CreateVersion7());

        var factory = Substitute.For<IMeterFactory>();
        factory.Create(Arg.Any<MeterOptions>()).Returns(ci => new Meter(ci.Arg<MeterOptions>()));
        using var metrics = new JourneyMetrics(factory);
        var broadcaster = Substitute.For<IJourneyMetricsBroadcaster>();
        var snapshotBuilder = new JourneyMetricsSnapshotBuilder(db);

        var runner = new JourneyEnrollmentRunner(
            db, externalClients, dispatcher, snapshotBuilder, broadcaster, metrics,
            NullLogger<JourneyEnrollmentRunner>.Instance);

        // Enroll on v1 -> AwaitingEmailDispatch (StepAttemptCount = 1)
        var e1 = await runner.TryEnrollAndRunAsync(journey, v1, contact, TestContext.Current.CancellationToken);
        e1.Should().NotBeNull();
        e1.EnrollmentNumber.Should().Be(1);

        // 1st reconciliation timeout -> retries (StepAttemptCount = 2)
        await runner.ProcessDueEnrollmentAsync(e1, TestContext.Current.CancellationToken);
        e1.Status.Should().Be(JourneyEnrollmentStatus.AwaitingEmailDispatch);
        e1.StepAttemptCount.Should().Be(2);

        // 2nd reconciliation timeout -> fails & archives drained v1 campaign
        await runner.ProcessDueEnrollmentAsync(e1, TestContext.Current.CancellationToken);
        e1.Status.Should().Be(JourneyEnrollmentStatus.Failed);
        await externalClients.Received(1).ArchiveJourneyStepCampaignAsync(tenantId, oldCampaignId, Arg.Any<CancellationToken>());

        // AllowAfterCompletion allows run #2 on v2
        var e2 = await runner.TryEnrollAndRunAsync(journey, v2, contact, TestContext.Current.CancellationToken);
        e2.Should().NotBeNull();
        e2.EnrollmentNumber.Should().Be(2);

        // EmailFailed marks e2 as Failed
        await runner.HandleEmailFailedAsync(tenantId, newCampaignId, contact.Id, e2.Id, "Hard bounce", TestContext.Current.CancellationToken);
        var reloadedE2 = await db.JourneyEnrollments.FirstAsync(x => x.Id == e2.Id, TestContext.Current.CancellationToken);
        reloadedE2.Status.Should().Be(JourneyEnrollmentStatus.Failed);
        reloadedE2.LastError.Should().Be("Hard bounce");

        // Verify ListJourneyEnrollments, ExitJourneyEnrollment, GetJourneyMetrics, JourneyResponse
        var listHandler = new ListJourneyEnrollmentsQueryHandler(db);
        var enrollments = await listHandler.Handle(
            new ListJourneyEnrollmentsQuery(tenantId, journey.Id, 1, 20, JourneyEnrollmentStatus.Failed, null),
            TestContext.Current.CancellationToken);
        enrollments.TotalCount.Should().Be(2);

        var metricsHandler = new GetJourneyMetricsQueryHandler(db, snapshotBuilder);
        var metricsSnap = await metricsHandler.Handle(
            new GetJourneyMetricsQuery(tenantId, journey.Id), TestContext.Current.CancellationToken);
        metricsSnap.FailedCount.Should().Be(2);

        var activeEnrollment = new JourneyEnrollment(tenantId, journey.Id, v2.Id, 2, Guid.NewGuid(), 1, "e2", DateTime.UtcNow);
        db.JourneyEnrollments.Add(activeEnrollment);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var exitHandler = new ExitJourneyEnrollmentCommandHandler(db, snapshotBuilder, broadcaster);
        await exitHandler.Handle(
            new ExitJourneyEnrollmentCommand(tenantId, journey.Id, activeEnrollment.Id),
            TestContext.Current.CancellationToken);
        (await db.JourneyEnrollments.FirstAsync(x => x.Id == activeEnrollment.Id, TestContext.Current.CancellationToken))
            .ExitReason.Should().Be(JourneyExitReason.ManualExit);

        var response = JourneyResponse.FromEntity(journey);
        response.Id.Should().Be(journey.Id);
        response.DraftDefinition.Nodes.Should().HaveCount(2);
    }

    [Fact]
    public async Task Runner_EvaluatesEngagementAndSegmentConditions_AndPublishEnrollsExistingContacts()
    {
        var options = new DbContextOptionsBuilder<JourneyDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new JourneyDbContext(options);

        var tenantId = Guid.NewGuid();
        var segmentId = Guid.NewGuid();
        var triggerCampId = Guid.NewGuid();
        var linkId = Guid.NewGuid();
        var contact = new ContactSearchDocument { Id = Guid.NewGuid(), TenantId = tenantId, Email = "vip@acme.com", Company = "Acme" };

        var graph = new JourneyGraphDefinition([
            new JourneyNodeDefinition("t1", JourneyNodeType.Trigger, NextNodeId: "c1", TriggerType: JourneyTriggerType.SegmentMatched, SegmentId: segmentId, EnrollExistingContactsOnActivation: true),
            new JourneyNodeDefinition("c1", JourneyNodeType.Condition, ConditionKind: JourneyConditionKind.SegmentOrAttribute, SegmentId: segmentId, TrueNodeId: "c2"),
            new JourneyNodeDefinition("c2", JourneyNodeType.Condition, ConditionKind: JourneyConditionKind.Engagement, SourceCampaignId: triggerCampId, EngagementOperator: JourneyEngagementOperator.HasClickedSpecificLink, LinkId: linkId)
        ]);
        var graphJson = JsonSerializer.Serialize(graph, JourneyServiceJsonContext.Default.JourneyGraphDefinition);
        var journey = new Journey(tenantId, "Seg + Eng", null, ReEnrollmentPolicy.OnceEver, graphJson);
        db.Journeys.Add(journey);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var externalClients = Substitute.For<IJourneyExternalClients>();
        externalClients.GetSegmentCriteriaAsync(tenantId, segmentId, Arg.Any<CancellationToken>())
            .Returns(new SegmentCriteria("company", "Acme", SegmentCriteriaOperation.Equals));
        externalClients.CheckContactsEngagementAsync(
                tenantId, triggerCampId, Arg.Any<IReadOnlyList<Guid>>(), EngagementCheckType.SpecificLinkClicked, linkId, Arg.Any<CancellationToken>())
            .Returns(new HashSet<Guid> { contact.Id });
        externalClients.StreamSegmentContactsAsync(tenantId, segmentId, Arg.Any<CancellationToken>())
            .Returns(ToAsyncEnumerable([contact]));

        var factory = Substitute.For<IMeterFactory>();
        factory.Create(Arg.Any<MeterOptions>()).Returns(ci => new Meter(ci.Arg<MeterOptions>()));
        using var metrics = new JourneyMetrics(factory);
        var runner = new JourneyEnrollmentRunner(
            db, externalClients, Substitute.For<IJourneyEmailBatchDispatcher>(),
            new JourneyMetricsSnapshotBuilder(db), Substitute.For<IJourneyMetricsBroadcaster>(),
            metrics, NullLogger<JourneyEnrollmentRunner>.Instance);

        var env = Substitute.For<IHostEnvironment>();
        env.EnvironmentName.Returns(Environments.Development);

        var version = journey.Publish(graph, graphJson);
        db.JourneyVersions.Add(version);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var enrolled = await runner.TryEnrollAndRunAsync(journey, version, contact, TestContext.Current.CancellationToken);
        enrolled.Should().NotBeNull();
        enrolled.Status.Should().Be(JourneyEnrollmentStatus.Completed);

        // PublishJourneyCommand with EnrollExistingContactsOnActivation = true
        var simpleGraph = new JourneyGraphDefinition([
            new JourneyNodeDefinition("t1", JourneyNodeType.Trigger, TriggerType: JourneyTriggerType.SegmentMatched, SegmentId: segmentId, EnrollExistingContactsOnActivation: true)
        ]);
        var j2 = new Journey(tenantId, "EnrollExisting", null, ReEnrollmentPolicy.OnceEver,
            JsonSerializer.Serialize(simpleGraph, JourneyServiceJsonContext.Default.JourneyGraphDefinition));
        db.Journeys.Add(j2);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var publishHandler = new PublishJourneyCommandHandler(
            db, externalClients, runner, env, NullLogger<PublishJourneyCommandHandler>.Instance);
        var publishedJ2 = await publishHandler.Handle(new PublishJourneyCommand(tenantId, j2.Id), TestContext.Current.CancellationToken);
        publishedJ2.Status.Should().Be(JourneyStatus.Active);

        // Validator edge cases
        JourneyGraphValidator.Validate(null).IsValid.Should().BeFalse();
        JourneyGraphValidator.Validate(new JourneyGraphDefinition([
            new JourneyNodeDefinition("", JourneyNodeType.Trigger),
            new JourneyNodeDefinition("d1", JourneyNodeType.Delay, NextNodeId: "d1", DurationValue: 0)
        ])).IsValid.Should().BeFalse();
        JourneyGraphValidator.Validate(new JourneyGraphDefinition([
            new JourneyNodeDefinition("t1", JourneyNodeType.Trigger, NextNodeId: "c1", TriggerType: JourneyTriggerType.SegmentMatched),
            new JourneyNodeDefinition("c1", JourneyNodeType.Condition, ConditionKind: JourneyConditionKind.Engagement, EngagementOperator: JourneyEngagementOperator.HasClickedSpecificLink)
        ])).IsValid.Should().BeFalse();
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
