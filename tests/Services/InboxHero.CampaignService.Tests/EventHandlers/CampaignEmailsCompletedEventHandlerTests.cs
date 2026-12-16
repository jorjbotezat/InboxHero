namespace InboxHero.CampaignService.Tests.EventHandlers;

public sealed class CampaignEmailsCompletedEventHandlerTests
{
    private static CampaignDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<CampaignDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static Campaign CreateCampaign(Guid tenantId) =>
        new(tenantId, "Newsletter", Guid.NewGuid(), Guid.NewGuid(), "Acme", "hello@acme.com", "Monthly Update");

    [Fact]
    public async Task Handle_RunningCampaign_RecordsStatsAndCompletes()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaign = CreateCampaign(tenantId);
        campaign.Schedule(DateTime.UtcNow.AddMinutes(1));
        campaign.Starting();
        campaign.Start();
        db.Campaigns.Add(campaign);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new CampaignEmailsCompletedEventHandler(db, NullLogger<CampaignEmailsCompletedEventHandler>.Instance);
        var evt = new CampaignEmailsCompletedEvent(campaign.Id, tenantId, TotalRecipients: 100, EmailsSent: 97, EmailsFailed: 3, DateTime.UtcNow);

        await handler.Handle(evt, TestContext.Current.CancellationToken);

        var reloaded = await db.Campaigns.SingleAsync(c => c.Id == campaign.Id, TestContext.Current.CancellationToken);
        reloaded.Status.Should().Be(CampaignStatus.Completed);
        reloaded.TotalRecipients.Should().Be(100);
        reloaded.EmailsSent.Should().Be(97);
        reloaded.EmailsFailed.Should().Be(3);
    }

    [Fact]
    public async Task Handle_CancelledCampaign_RecordsStatsWithoutThrowingOrCompleting()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaign = CreateCampaign(tenantId);
        campaign.Schedule(DateTime.UtcNow.AddMinutes(1));
        campaign.Starting();
        campaign.Start();
        campaign.Cancel();
        db.Campaigns.Add(campaign);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new CampaignEmailsCompletedEventHandler(db, NullLogger<CampaignEmailsCompletedEventHandler>.Instance);
        var evt = new CampaignEmailsCompletedEvent(campaign.Id, tenantId, TotalRecipients: 50, EmailsSent: 20, EmailsFailed: 1, DateTime.UtcNow);

        await handler.Handle(evt, TestContext.Current.CancellationToken);

        var reloaded = await db.Campaigns.SingleAsync(c => c.Id == campaign.Id, TestContext.Current.CancellationToken);
        reloaded.Status.Should().Be(CampaignStatus.Cancelled);
        reloaded.TotalRecipients.Should().Be(50);
        reloaded.EmailsSent.Should().Be(20);
        reloaded.EmailsFailed.Should().Be(1);
    }

    [Fact]
    public async Task Handle_MissingCampaign_IgnoresEventGracefully()
    {
        await using var db = CreateDbContext();
        var handler = new CampaignEmailsCompletedEventHandler(db, NullLogger<CampaignEmailsCompletedEventHandler>.Instance);
        var evt = new CampaignEmailsCompletedEvent(Guid.NewGuid(), Guid.NewGuid(), 10, 10, 0, DateTime.UtcNow);

        var act = () => handler.Handle(evt, TestContext.Current.CancellationToken);

        await act.Should().NotThrowAsync();
    }
}
