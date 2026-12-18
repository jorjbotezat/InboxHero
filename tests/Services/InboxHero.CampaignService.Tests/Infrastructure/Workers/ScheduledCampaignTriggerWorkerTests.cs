namespace InboxHero.CampaignService.Tests.Infrastructure.Workers;

public sealed class ScheduledCampaignTriggerWorkerTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task TriggerDueCampaignsAsync_ClaimsDueScheduledCampaigns_TransitionsToStarting_AndWritesOutbox()
    {
        var dbName = Guid.NewGuid().ToString();
        using var provider = BuildServiceProvider(dbName);

        var dueCampaign = CreateCampaign();
        dueCampaign.Schedule(DateTime.UtcNow.AddHours(1));

        var futureCampaign = CreateCampaign();
        futureCampaign.Schedule(DateTime.UtcNow.AddHours(2));

        var draftCampaign = CreateCampaign();

        var alreadyStartingCampaign = CreateCampaign();
        alreadyStartingCampaign.Schedule(DateTime.UtcNow.AddHours(1));
        alreadyStartingCampaign.Starting();

        using (var seedScope = provider.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<CampaignDbContext>();
            db.Campaigns.AddRange(dueCampaign, futureCampaign, draftCampaign, alreadyStartingCampaign);
            db.Entry(dueCampaign).Property(c => c.ScheduledAt).CurrentValue = DateTime.UtcNow.AddMinutes(-5);
            db.Entry(alreadyStartingCampaign).Property(c => c.ScheduledAt).CurrentValue = DateTime.UtcNow.AddMinutes(-10);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        using var worker = new ScheduledCampaignTriggerWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ScheduledCampaignTriggerWorker>.Instance);

        var claimedCount = await worker.TriggerDueCampaignsAsync(TestContext.Current.CancellationToken);

        claimedCount.Should().Be(1);

        using var verifyScope = provider.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<CampaignDbContext>();

        var reloadedDue = await verifyDb.Campaigns.FirstAsync(
            c => c.Id == dueCampaign.Id, TestContext.Current.CancellationToken);
        reloadedDue.Status.Should().Be(CampaignStatus.Starting);

        var reloadedFuture = await verifyDb.Campaigns.FirstAsync(
            c => c.Id == futureCampaign.Id, TestContext.Current.CancellationToken);
        reloadedFuture.Status.Should().Be(CampaignStatus.Scheduled);

        var reloadedDraft = await verifyDb.Campaigns.FirstAsync(
            c => c.Id == draftCampaign.Id, TestContext.Current.CancellationToken);
        reloadedDraft.Status.Should().Be(CampaignStatus.Draft);

        var outboxMessages = await verifyDb.OutboxMessages.ToListAsync(TestContext.Current.CancellationToken);
        outboxMessages.Should().ContainSingle();
        outboxMessages[0].Type.Should().Be(nameof(CampaignStartingDomainEvent));
        outboxMessages[0].TenantId.Should().Be(dueCampaign.TenantId);
        outboxMessages[0].Processed.Should().BeFalse();

        var deserialized = JsonSerializer.Deserialize<CampaignStartingDomainEvent>(outboxMessages[0].Payload, JsonOptions);
        deserialized.Should().NotBeNull();
        deserialized.CampaignId.Should().Be(dueCampaign.Id);
        deserialized.TenantId.Should().Be(dueCampaign.TenantId);
    }

    [Fact]
    public async Task TriggerDueCampaignsAsync_WhenNoDueCampaigns_ReturnsZeroAndWritesNoOutboxMessages()
    {
        var dbName = Guid.NewGuid().ToString();
        using var provider = BuildServiceProvider(dbName);

        using var worker = new ScheduledCampaignTriggerWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ScheduledCampaignTriggerWorker>.Instance);

        var claimedCount = await worker.TriggerDueCampaignsAsync(TestContext.Current.CancellationToken);

        claimedCount.Should().Be(0);

        using var verifyScope = provider.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<CampaignDbContext>();
        var outboxMessages = await verifyDb.OutboxMessages.ToListAsync(TestContext.Current.CancellationToken);
        outboxMessages.Should().BeEmpty();
    }

    [Fact]
    public async Task TriggerDueCampaignsAsync_SecondInvocation_DoesNotReclaimAlreadyStartingCampaign()
    {
        var dbName = Guid.NewGuid().ToString();
        using var provider = BuildServiceProvider(dbName);

        var dueCampaign = CreateCampaign();
        dueCampaign.Schedule(DateTime.UtcNow.AddHours(1));

        using (var seedScope = provider.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<CampaignDbContext>();
            db.Campaigns.Add(dueCampaign);
            db.Entry(dueCampaign).Property(c => c.ScheduledAt).CurrentValue = DateTime.UtcNow.AddMinutes(-2);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        using var worker = new ScheduledCampaignTriggerWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ScheduledCampaignTriggerWorker>.Instance);

        var firstCount = await worker.TriggerDueCampaignsAsync(TestContext.Current.CancellationToken);
        var secondCount = await worker.TriggerDueCampaignsAsync(TestContext.Current.CancellationToken);

        firstCount.Should().Be(1);
        secondCount.Should().Be(0);
    }

    [Fact]
    public async Task StartAsync_TriggersDueCampaignAndStopsCleanly()
    {
        var dbName = Guid.NewGuid().ToString();
        using var provider = BuildServiceProvider(dbName);

        var dueCampaign = CreateCampaign();
        dueCampaign.Schedule(DateTime.UtcNow.AddHours(1));

        using (var seedScope = provider.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<CampaignDbContext>();
            db.Campaigns.Add(dueCampaign);
            db.Entry(dueCampaign).Property(c => c.ScheduledAt).CurrentValue = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        using var worker = new ScheduledCampaignTriggerWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ScheduledCampaignTriggerWorker>.Instance);

        await worker.StartAsync(TestContext.Current.CancellationToken);

        var deadline = DateTime.UtcNow.AddSeconds(5);
        CampaignStatus status;
        do
        {
            using var checkScope = provider.CreateScope();
            var db = checkScope.ServiceProvider.GetRequiredService<CampaignDbContext>();
            status = (await db.Campaigns.FirstAsync(c => c.Id == dueCampaign.Id, TestContext.Current.CancellationToken)).Status;
            if (status == CampaignStatus.Starting)
            {
                break;
            }
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
        while (DateTime.UtcNow < deadline);

        await worker.StopAsync(TestContext.Current.CancellationToken);

        status.Should().Be(CampaignStatus.Starting);
    }

    [Fact]
    public async Task StartAsync_DrainsMultipleBatches_WhenMoreCampaignsThanBatchSize()
    {
        var dbName = Guid.NewGuid().ToString();
        using var provider = BuildServiceProvider(dbName);

        var first = CreateCampaign();
        first.Schedule(DateTime.UtcNow.AddHours(1));
        var second = CreateCampaign();
        second.Schedule(DateTime.UtcNow.AddHours(1));

        using (var seedScope = provider.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<CampaignDbContext>();
            db.Campaigns.AddRange(first, second);
            db.Entry(first).Property(c => c.ScheduledAt).CurrentValue = DateTime.UtcNow.AddMinutes(-2);
            db.Entry(second).Property(c => c.ScheduledAt).CurrentValue = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        using var worker = new ScheduledCampaignTriggerWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ScheduledCampaignTriggerWorker>.Instance,
            TimeSpan.FromMilliseconds(20),
            batchSize: 1);

        await worker.StartAsync(TestContext.Current.CancellationToken);

        var deadline = DateTime.UtcNow.AddSeconds(5);
        int startedCount;
        do
        {
            using var checkScope = provider.CreateScope();
            var db = checkScope.ServiceProvider.GetRequiredService<CampaignDbContext>();
            startedCount = await db.Campaigns.CountAsync(c => c.Status == CampaignStatus.Starting, TestContext.Current.CancellationToken);
            if (startedCount == 2)
            {
                break;
            }

            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
        while (DateTime.UtcNow < deadline);

        await worker.StopAsync(TestContext.Current.CancellationToken);

        startedCount.Should().Be(2);
    }

    [Fact]
    public async Task StartAsync_LogsAndContinues_WhenScopeCreationThrows()
    {
        var calls = 0;
        var secondTick = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var scopeFactory = Substitute.For<IServiceScopeFactory>();
        scopeFactory.CreateScope().Returns(_ =>
        {
            if (Interlocked.Increment(ref calls) >= 2)
            {
                secondTick.TrySetResult();
            }

            throw new InvalidOperationException("Simulated transient DB failure");
        });

        using var worker = new ScheduledCampaignTriggerWorker(
            scopeFactory,
            NullLogger<ScheduledCampaignTriggerWorker>.Instance,
            TimeSpan.FromMilliseconds(20),
            batchSize: 10);

        await worker.StartAsync(TestContext.Current.CancellationToken);
        await secondTick.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await worker.StopAsync(TestContext.Current.CancellationToken);

        calls.Should().BeGreaterThanOrEqualTo(2);
    }

    private static ServiceProvider BuildServiceProvider(string dbName)
    {
        var services = new ServiceCollection();
        services.AddDbContext<CampaignDbContext>(options => options.UseInMemoryDatabase(dbName));
        return services.BuildServiceProvider();
    }

    private static Campaign CreateCampaign() =>
        new(
            Guid.NewGuid(),
            "Scheduled Promo",
            Guid.NewGuid(),
            Guid.NewGuid(),
            "InboxHero",
            "hello@inboxhero.io",
            "Subject");
}
