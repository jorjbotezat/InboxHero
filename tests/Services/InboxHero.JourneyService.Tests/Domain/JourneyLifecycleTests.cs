namespace InboxHero.JourneyService.Tests.Domain;

public sealed class JourneyLifecycleTests
{
    [Fact]
    public async Task CreateUpdatePublishPauseResumeStop_FullLifecycleSucceeds()
    {
        var options = new DbContextOptionsBuilder<JourneyDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new JourneyDbContext(options);

        var tenantId = Guid.NewGuid();
        var stepCampaignId = Guid.NewGuid();
        var externalClients = Substitute.For<IJourneyExternalClients>();
        var runner = Substitute.For<IJourneyEnrollmentRunner>();
        var env = Substitute.For<IHostEnvironment>();
        env.EnvironmentName.Returns(Environments.Development);

        var createHandler = new CreateJourneyCommandHandler(db, NullLogger<CreateJourneyCommandHandler>.Instance);
        var created = await createHandler.Handle(
            new CreateJourneyCommand(tenantId, "Welcome Series", "New user onboarding", ReEnrollmentPolicy.OnceEver, null),
            TestContext.Current.CancellationToken);

        created.Status.Should().Be(JourneyStatus.Draft);

        var graph = new JourneyGraphDefinition([
            new JourneyNodeDefinition("t1", JourneyNodeType.Trigger, NextNodeId: "e1", TriggerType: JourneyTriggerType.ContactCreated),
            new JourneyNodeDefinition("e1", JourneyNodeType.SendEmail, CampaignId: stepCampaignId)
        ]);

        var updateHandler = new UpdateJourneyDraftCommandHandler(db, NullLogger<UpdateJourneyDraftCommandHandler>.Instance);
        await updateHandler.Handle(
            new UpdateJourneyDraftCommand(tenantId, created.Id, "Welcome v1", "Updated", ReEnrollmentPolicy.AllowAfterCompletion, graph),
            TestContext.Current.CancellationToken);

        var publishHandler = new PublishJourneyCommandHandler(
            db, externalClients, runner, env, NullLogger<PublishJourneyCommandHandler>.Instance);
        var published = await publishHandler.Handle(
            new PublishJourneyCommand(tenantId, created.Id),
            TestContext.Current.CancellationToken);

        published.Status.Should().Be(JourneyStatus.Active);
        published.ActiveVersionNumber.Should().Be(1);
        await externalClients.Received(1).ActivateJourneyStepCampaignAsync(tenantId, stepCampaignId, Arg.Any<CancellationToken>());

        var pauseHandler = new PauseJourneyCommandHandler(db);
        var paused = await pauseHandler.Handle(new PauseJourneyCommand(tenantId, created.Id), TestContext.Current.CancellationToken);
        paused.Status.Should().Be(JourneyStatus.Paused);

        var resumeHandler = new ResumeJourneyCommandHandler(db);
        var resumed = await resumeHandler.Handle(new ResumeJourneyCommand(tenantId, created.Id), TestContext.Current.CancellationToken);
        resumed.Status.Should().Be(JourneyStatus.Active);

        var historyHandler = new GetJourneyHistoryQueryHandler(new SqlJourneyHistoryReader(db));
        var history = await historyHandler.Handle(new GetJourneyHistoryQuery(tenantId, created.Id), TestContext.Current.CancellationToken);
        history.Should().ContainSingle(h => h.JourneyId == created.Id && h.ActiveVersionNumber == 1);

        var listHandler = new ListJourneysQueryHandler(db);
        var list = await listHandler.Handle(new ListJourneysQuery(tenantId, 1, 20, JourneyStatus.Active), TestContext.Current.CancellationToken);
        list.Items.Should().ContainSingle(i => i.Id == created.Id && i.TriggerType == JourneyTriggerType.ContactCreated);

        var getHandler = new GetJourneyQueryHandler(db);
        var fetched = await getHandler.Handle(new GetJourneyQuery(tenantId, created.Id), TestContext.Current.CancellationToken);
        fetched.Name.Should().Be("Welcome v1");

        var stopHandler = new StopJourneyCommandHandler(db, NullLogger<StopJourneyCommandHandler>.Instance);
        var stopped = await stopHandler.Handle(new StopJourneyCommand(tenantId, created.Id), TestContext.Current.CancellationToken);
        stopped.Status.Should().Be(JourneyStatus.Stopped);
    }
}
