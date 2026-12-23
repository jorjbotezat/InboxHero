namespace InboxHero.CampaignService.Tests.Domain;

public sealed class JourneyStepCampaignTests
{
    [Fact]
    public void CreateJourneyStep_SetsKindAndNullSegmentId()
    {
        var tenantId = Guid.NewGuid();
        var templateId = Guid.NewGuid();
        var journeyId = Guid.NewGuid();

        var campaign = Campaign.CreateJourneyStep(
            tenantId, "Welcome Email", templateId, "Acme", "hello@acme.com", "Welcome!", journeyId);

        campaign.Kind.Should().Be(CampaignKind.JourneyStep);
        campaign.SegmentId.Should().BeNull();
        campaign.JourneyId.Should().Be(journeyId);
        campaign.Status.Should().Be(CampaignStatus.Draft);
    }

    [Fact]
    public void BroadcastMutations_OnJourneyStepCampaign_ThrowBadRequestException()
    {
        var campaign = Campaign.CreateJourneyStep(
            Guid.NewGuid(), "Welcome Email", Guid.NewGuid(), "Acme", "hello@acme.com", "Welcome!");

        var expectedMessage = "Journey step campaigns are managed by their parent Journey.";

        campaign.Invoking(c => c.Schedule(DateTime.UtcNow.AddHours(1)))
            .Should().Throw<BadRequestException>().WithMessage(expectedMessage);
        campaign.Invoking(c => c.Pause())
            .Should().Throw<BadRequestException>().WithMessage(expectedMessage);
        campaign.Invoking(c => c.Resume())
            .Should().Throw<BadRequestException>().WithMessage(expectedMessage);
        campaign.Invoking(c => c.Cancel())
            .Should().Throw<BadRequestException>().WithMessage(expectedMessage);
        campaign.Invoking(c => c.Starting())
            .Should().Throw<BadRequestException>().WithMessage(expectedMessage);
        campaign.Invoking(c => c.Start())
            .Should().Throw<BadRequestException>().WithMessage(expectedMessage);
        campaign.Invoking(c => c.Complete())
            .Should().Throw<BadRequestException>().WithMessage(expectedMessage);
    }

    [Fact]
    public void ActivateAndArchiveJourneyStep_TransitionsStatusCleanly()
    {
        var campaign = Campaign.CreateJourneyStep(
            Guid.NewGuid(), "Welcome Email", Guid.NewGuid(), "Acme", "hello@acme.com", "Welcome!");

        campaign.ActivateJourneyStep();
        campaign.Status.Should().Be(CampaignStatus.Running);

        campaign.IncrementStats(10, 9, 1);
        campaign.IncrementStats(5, 5, 0);
        campaign.TotalRecipients.Should().Be(15);
        campaign.EmailsSent.Should().Be(14);
        campaign.EmailsFailed.Should().Be(1);

        campaign.ArchiveJourneyStep();
        campaign.Status.Should().Be(CampaignStatus.Completed);
        campaign.CompletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task ListCampaignsQueryHandler_FiltersByKind()
    {
        var options = new DbContextOptionsBuilder<CampaignDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new CampaignDbContext(options);

        var tenantId = Guid.NewGuid();
        db.Campaigns.Add(new Campaign(tenantId, "Broadcast 1", Guid.NewGuid(), Guid.NewGuid(), "Acme", "a@b.com", "Subj"));
        db.Campaigns.Add(Campaign.CreateJourneyStep(tenantId, "Journey Email 1", Guid.NewGuid(), "Acme", "a@b.com", "Subj"));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new ListCampaignsQueryHandler(db);

        var broadcasts = await handler.Handle(
            new ListCampaignsQuery(tenantId, 1, 20, null, null, null, CampaignKind.Broadcast),
            TestContext.Current.CancellationToken);
        var journeySteps = await handler.Handle(
            new ListCampaignsQuery(tenantId, 1, 20, null, null, null, CampaignKind.JourneyStep),
            TestContext.Current.CancellationToken);

        broadcasts.Items.Should().ContainSingle(c => c.Name == "Broadcast 1");
        journeySteps.Items.Should().ContainSingle(c => c.Name == "Journey Email 1");

        var journeyResponse = new InboxHero.CampaignService.Features.Campaigns.CampaignResponse(journeySteps.Items.Single());
        journeyResponse.Kind.Should().Be(CampaignKind.JourneyStep);
        journeyResponse.SegmentId.Should().BeNull();
    }

    [Fact]
    public void UpdateJourneyStep_UpdatesFieldsAndRejectsBroadcastCampaigns()
    {
        var journeyId = Guid.NewGuid();
        var step = Campaign.CreateJourneyStep(
            Guid.NewGuid(), "Old", Guid.NewGuid(), "OldFrom", "old@acme.com", "Old Subj", journeyId);
        var newTpl = Guid.NewGuid();

        step.UpdateJourneyStep("New", newTpl, "NewFrom", "new@acme.com", "New Subj", journeyId);
        step.Name.Should().Be("New");
        step.TemplateId.Should().Be(newTpl);
        step.Subject.Should().Be("New Subj");

        var broadcast = new Campaign(Guid.NewGuid(), "B", Guid.NewGuid(), Guid.NewGuid(), "Acme", "a@b.com", "Subj");
        broadcast.Invoking(c => c.UpdateJourneyStep("X", newTpl, "F", "f@b.com", "S", null))
            .Should().Throw<BadRequestException>();
    }
}
