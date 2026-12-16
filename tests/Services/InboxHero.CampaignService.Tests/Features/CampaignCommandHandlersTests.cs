namespace InboxHero.CampaignService.Tests.Features;

public sealed class CampaignCommandHandlersTests
{
    private static CampaignDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<CampaignDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static Campaign CreateDraftCampaign(Guid tenantId, string name = "Launch Campaign") =>
        new(tenantId, name, Guid.NewGuid(), Guid.NewGuid(), "Acme", "hello@acme.com", "Big News");

    [Fact]
    public async Task Create_ValidCommand_PersistsDraftCampaign()
    {
        await using var db = CreateDbContext();
        var handler = new CreateCampaignCommandHandler(db, NullLogger<CreateCampaignCommandHandler>.Instance);
        var tenantId = Guid.NewGuid();
        var templateId = Guid.NewGuid();
        var segmentId = Guid.NewGuid();

        var result = await handler.Handle(
            new CreateCampaignCommand(tenantId, "Spring Promo", templateId, segmentId, "InboxHero", "news@inboxhero.io", "Spring Sale"),
            TestContext.Current.CancellationToken);

        result.Id.Should().NotBeEmpty();
        result.TenantId.Should().Be(tenantId);
        result.Status.Should().Be(CampaignStatus.Draft);
        (await db.Campaigns.CountAsync(TestContext.Current.CancellationToken)).Should().Be(1);
    }

    [Fact]
    public async Task Schedule_ExistingDraftCampaign_TransitionsToScheduled()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaign = CreateDraftCampaign(tenantId);
        db.Campaigns.Add(campaign);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var scheduledAt = DateTime.UtcNow.AddHours(2);
        var handler = new ScheduleCampaignCommandHandler(db, NullLogger<ScheduleCampaignCommandHandler>.Instance);

        var result = await handler.Handle(
            new ScheduleCampaignCommand(campaign.Id, tenantId, scheduledAt),
            TestContext.Current.CancellationToken);

        result.Status.Should().Be(CampaignStatus.Scheduled);
        result.ScheduledAt.Should().Be(scheduledAt);
    }

    [Fact]
    public async Task Schedule_DifferentTenantOrMissing_ThrowsNotFoundException()
    {
        await using var db = CreateDbContext();
        var campaign = CreateDraftCampaign(Guid.NewGuid());
        db.Campaigns.Add(campaign);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new ScheduleCampaignCommandHandler(db, NullLogger<ScheduleCampaignCommandHandler>.Instance);
        var act = () => handler.Handle(
            new ScheduleCampaignCommand(campaign.Id, Guid.NewGuid(), DateTime.UtcNow.AddHours(1)),
            TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Pause_RunningCampaign_TransitionsToPaused()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaign = CreateDraftCampaign(tenantId);
        campaign.Schedule(DateTime.UtcNow.AddMinutes(5));
        campaign.Starting();
        campaign.Start();
        db.Campaigns.Add(campaign);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new PauseCampaignCommandHandler(db, NullLogger<PauseCampaignCommandHandler>.Instance);
        var result = await handler.Handle(
            new PauseCampaignCommand(campaign.Id, tenantId),
            TestContext.Current.CancellationToken);

        result.Status.Should().Be(CampaignStatus.Paused);
    }

    [Fact]
    public async Task Pause_MissingCampaign_ThrowsNotFoundException()
    {
        await using var db = CreateDbContext();
        var handler = new PauseCampaignCommandHandler(db, NullLogger<PauseCampaignCommandHandler>.Instance);

        var act = () => handler.Handle(
            new PauseCampaignCommand(Guid.NewGuid(), Guid.NewGuid()),
            TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Resume_PausedCampaign_TransitionsToRunning()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaign = CreateDraftCampaign(tenantId);
        campaign.Schedule(DateTime.UtcNow.AddMinutes(5));
        campaign.Starting();
        campaign.Start();
        campaign.Pause();
        db.Campaigns.Add(campaign);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new ResumeCampaignCommandHandler(db, NullLogger<ResumeCampaignCommandHandler>.Instance);
        var result = await handler.Handle(
            new ResumeCampaignCommand(campaign.Id, tenantId),
            TestContext.Current.CancellationToken);

        result.Status.Should().Be(CampaignStatus.Running);
    }

    [Fact]
    public async Task Resume_MissingCampaign_ThrowsNotFoundException()
    {
        await using var db = CreateDbContext();
        var handler = new ResumeCampaignCommandHandler(db, NullLogger<ResumeCampaignCommandHandler>.Instance);

        var act = () => handler.Handle(
            new ResumeCampaignCommand(Guid.NewGuid(), Guid.NewGuid()),
            TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Cancel_ScheduledCampaign_TransitionsToCancelled()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaign = CreateDraftCampaign(tenantId);
        campaign.Schedule(DateTime.UtcNow.AddHours(1));
        db.Campaigns.Add(campaign);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new CancelCampaignCommandHandler(db, NullLogger<CancelCampaignCommandHandler>.Instance);
        var result = await handler.Handle(
            new CancelCampaignCommand(campaign.Id, tenantId),
            TestContext.Current.CancellationToken);

        result.Status.Should().Be(CampaignStatus.Cancelled);
    }

    [Fact]
    public async Task Cancel_MissingCampaign_ThrowsNotFoundException()
    {
        await using var db = CreateDbContext();
        var handler = new CancelCampaignCommandHandler(db, NullLogger<CancelCampaignCommandHandler>.Instance);

        var act = () => handler.Handle(
            new CancelCampaignCommand(Guid.NewGuid(), Guid.NewGuid()),
            TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<NotFoundException>();
    }
}
