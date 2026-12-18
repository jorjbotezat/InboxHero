namespace InboxHero.CampaignService.Tests.EventHandlers;

public sealed class CampaignFailedEventHandlerTests
{
    [Theory]
    [InlineData(CampaignStatus.Starting)]
    [InlineData(CampaignStatus.Running)]
    public async Task Handle_WhenCampaignIsStartingOrRunning_TransitionsToFailed(CampaignStatus initialStatus)
    {
        await using var dbContext = CreateDbContext();
        var campaign = CreateCampaignInStatus(initialStatus);
        dbContext.Campaigns.Add(campaign);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new CampaignFailedEventHandler(dbContext, NullLogger<CampaignFailedEventHandler>.Instance);
        var evt = new CampaignFailedEvent(campaign.Id, campaign.TenantId, "Missing Redis template", DateTime.UtcNow);

        await handler.Handle(evt, TestContext.Current.CancellationToken);

        var reloaded = await dbContext.Campaigns.FirstAsync(
            c => c.Id == campaign.Id, TestContext.Current.CancellationToken);
        reloaded.Status.Should().Be(CampaignStatus.Failed);
        reloaded.DomainEvents.OfType<CampaignFailedDomainEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task Handle_WhenCampaignNotFound_DoesNotThrow()
    {
        await using var dbContext = CreateDbContext();
        var handler = new CampaignFailedEventHandler(dbContext, NullLogger<CampaignFailedEventHandler>.Instance);
        var evt = new CampaignFailedEvent(Guid.NewGuid(), Guid.NewGuid(), "Unknown campaign", DateTime.UtcNow);

        var act = () => handler.Handle(evt, TestContext.Current.CancellationToken);

        await act.Should().NotThrowAsync();
    }

    [Theory]
    [InlineData(CampaignStatus.Draft)]
    [InlineData(CampaignStatus.Scheduled)]
    [InlineData(CampaignStatus.Completed)]
    [InlineData(CampaignStatus.Cancelled)]
    [InlineData(CampaignStatus.Failed)]
    public async Task Handle_WhenCampaignNotStartingOrRunning_IsIdempotent(CampaignStatus initialStatus)
    {
        await using var dbContext = CreateDbContext();
        var campaign = CreateCampaignInStatus(initialStatus);
        campaign.ClearDomainEvents();
        dbContext.Campaigns.Add(campaign);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new CampaignFailedEventHandler(dbContext, NullLogger<CampaignFailedEventHandler>.Instance);
        var evt = new CampaignFailedEvent(campaign.Id, campaign.TenantId, "Late failure event", DateTime.UtcNow);

        await handler.Handle(evt, TestContext.Current.CancellationToken);

        var reloaded = await dbContext.Campaigns.FirstAsync(
            c => c.Id == campaign.Id, TestContext.Current.CancellationToken);
        reloaded.Status.Should().Be(initialStatus);
        reloaded.DomainEvents.Should().BeEmpty();
    }

    private static CampaignDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<CampaignDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new CampaignDbContext(options);
    }

    private static Campaign CreateCampaignInStatus(CampaignStatus status)
    {
        var campaign = new Campaign(
            Guid.NewGuid(),
            "Promo",
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Team",
            "team@inboxhero.io",
            "Subject");

        switch (status)
        {
            case CampaignStatus.Draft:
                break;
            case CampaignStatus.Scheduled:
                campaign.Schedule(DateTime.UtcNow.AddHours(1));
                break;
            case CampaignStatus.Starting:
                campaign.Schedule(DateTime.UtcNow.AddHours(1));
                campaign.Starting();
                break;
            case CampaignStatus.Running:
                campaign.Schedule(DateTime.UtcNow.AddHours(1));
                campaign.Starting();
                campaign.Start();
                break;
            case CampaignStatus.Completed:
                campaign.Schedule(DateTime.UtcNow.AddHours(1));
                campaign.Starting();
                campaign.Start();
                campaign.Complete();
                break;
            case CampaignStatus.Cancelled:
                campaign.Cancel();
                break;
            case CampaignStatus.Failed:
                campaign.Failed();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(status), status, null);
        }

        return campaign;
    }
}
