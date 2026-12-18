namespace InboxHero.CampaignService.Tests.Features;

public sealed class CampaignQueryHandlersTests
{
    private static CampaignDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<CampaignDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static Campaign CreateCampaign(Guid tenantId, string name) =>
        new(tenantId, name, Guid.NewGuid(), Guid.NewGuid(), "Acme", "hello@acme.com", "Subject");

    [Fact]
    public async Task Get_ExistingCampaignForTenant_ReturnsCampaign()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaign = CreateCampaign(tenantId, "Welcome");
        db.Campaigns.Add(campaign);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new GetCampaignQueryHandler(db, NullLogger<GetCampaignQueryHandler>.Instance);
        var result = await handler.Handle(new GetCampaignQuery(campaign.Id, tenantId), TestContext.Current.CancellationToken);

        result.Id.Should().Be(campaign.Id);
        result.Name.Should().Be("Welcome");
    }

    [Fact]
    public async Task Get_WrongTenant_ThrowsNotFoundException()
    {
        await using var db = CreateDbContext();
        var campaign = CreateCampaign(Guid.NewGuid(), "Private");
        db.Campaigns.Add(campaign);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new GetCampaignQueryHandler(db, NullLogger<GetCampaignQueryHandler>.Instance);
        var act = () => handler.Handle(new GetCampaignQuery(campaign.Id, Guid.NewGuid()), TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task List_FiltersByTenantStatusAndDateRange_AndPaginates()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();

        var draft = CreateCampaign(tenantId, "Draft 1");
        var scheduled1 = CreateCampaign(tenantId, "Scheduled 1");
        scheduled1.Schedule(DateTime.UtcNow.AddHours(1));
        var scheduled2 = CreateCampaign(tenantId, "Scheduled 2");
        scheduled2.Schedule(DateTime.UtcNow.AddHours(2));
        var otherTenantCampaign = CreateCampaign(otherTenantId, "Other Tenant");
        otherTenantCampaign.Schedule(DateTime.UtcNow.AddHours(1));

        db.Campaigns.AddRange(draft, scheduled1, scheduled2, otherTenantCampaign);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new ListCampaignsQueryHandler(db);

        var scheduledPage = await handler.Handle(
            new ListCampaignsQuery(
                tenantId,
                Page: 1,
                PageSize: 1,
                Status: CampaignStatus.Scheduled,
                FromDate: DateTime.UtcNow.AddMinutes(-5),
                ToDate: DateTime.UtcNow.AddMinutes(5)),
            TestContext.Current.CancellationToken);

        scheduledPage.TotalCount.Should().Be(2);
        var single = scheduledPage.Items.Should().ContainSingle().Subject;
        single.TenantId.Should().Be(tenantId);
        single.Status.Should().Be(CampaignStatus.Scheduled);
    }

    [Fact]
    public async Task List_OutsideDateWindow_ReturnsEmptyResult()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        db.Campaigns.Add(CreateCampaign(tenantId, "Today"));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new ListCampaignsQueryHandler(db);
        var result = await handler.Handle(
            new ListCampaignsQuery(tenantId, 1, 10, null, DateTime.UtcNow.AddDays(1), DateTime.UtcNow.AddDays(2)),
            TestContext.Current.CancellationToken);

        result.TotalCount.Should().Be(0);
        result.Items.Should().BeEmpty();
    }
}
