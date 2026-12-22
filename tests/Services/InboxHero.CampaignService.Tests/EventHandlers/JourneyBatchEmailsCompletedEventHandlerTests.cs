namespace InboxHero.CampaignService.Tests.EventHandlers;

public sealed class JourneyBatchEmailsCompletedEventHandlerTests
{
    [Fact]
    public async Task Handle_IncrementsJourneyStepCampaignStats_WithoutCompletingCampaign()
    {
        var options = new DbContextOptionsBuilder<CampaignDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new CampaignDbContext(options);

        var tenantId = Guid.NewGuid();
        var journeyId = Guid.NewGuid();
        var campaign = Campaign.CreateJourneyStep(
            tenantId, "Step 1", Guid.NewGuid(), "Acme", "hello@acme.com", "Hi", journeyId);
        campaign.ActivateJourneyStep();
        db.Campaigns.Add(campaign);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new JourneyBatchEmailsCompletedEventHandler(
            db, NullLogger<JourneyBatchEmailsCompletedEventHandler>.Instance);

        await handler.Handle(
            new JourneyBatchEmailsCompletedEvent(
                Guid.NewGuid(), journeyId, campaign.Id, tenantId, 20, 18, 2, DateTime.UtcNow),
            TestContext.Current.CancellationToken);

        var reloaded = await db.Campaigns.SingleAsync(TestContext.Current.CancellationToken);
        reloaded.Status.Should().Be(CampaignStatus.Running);
        reloaded.TotalRecipients.Should().Be(20);
        reloaded.EmailsSent.Should().Be(18);
        reloaded.EmailsFailed.Should().Be(2);
    }
}
