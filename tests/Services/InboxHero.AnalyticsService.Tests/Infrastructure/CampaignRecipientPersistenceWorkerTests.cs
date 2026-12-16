namespace InboxHero.AnalyticsService.Tests.Infrastructure;

public sealed class CampaignRecipientPersistenceWorkerTests
{
    private static AnalyticsDbContext CreateDbContext(string dbName)
    {
        var options = new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        return new AnalyticsDbContext(options);
    }

    private static IServiceScopeFactory CreateScopeFactory(string dbName)
    {
        var services = new ServiceCollection();
        services.AddDbContext<AnalyticsDbContext>(o => o.UseInMemoryDatabase(dbName));
        var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IServiceScopeFactory>();
    }

    [Fact]
    public async Task Queue_DeduplicatesPendingItems_AndAllowsReEnqueueAfterMarkCompleted()
    {
        var queue = new CampaignRecipientPersistenceQueue(capacity: 16);
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var evt = CreateDomainEvent(campaignId, tenantId);

        await queue.EnqueueAsync(evt, TestContext.Current.CancellationToken);
        await queue.EnqueueAsync(evt, TestContext.Current.CancellationToken);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await using var enumerator = queue.DequeueAllAsync(cts.Token).GetAsyncEnumerator(cts.Token);

        (await enumerator.MoveNextAsync()).Should().BeTrue();
        enumerator.Current.Should().Be(evt);

        queue.MarkCompleted(tenantId, campaignId);

        await queue.EnqueueAsync(evt, TestContext.Current.CancellationToken);
        (await enumerator.MoveNextAsync()).Should().BeTrue();
        enumerator.Current.Should().Be(evt);
    }

    [Fact]
    public async Task ProcessItemAsync_WhenSnapshotMissing_SkipsAndMarksCompleted()
    {
        var dbName = Guid.NewGuid().ToString();
        var queue = Substitute.For<ICampaignRecipientPersistenceQueue>();
        var redis = Substitute.For<IConnectionMultiplexer>();
        var worker = new CampaignRecipientPersistenceWorker(
            queue,
            CreateScopeFactory(dbName),
            redis,
            NullLogger<CampaignRecipientPersistenceWorker>.Instance);

        var evt = CreateDomainEvent(Guid.NewGuid(), Guid.NewGuid());

        await worker.ProcessItemAsync(evt, TestContext.Current.CancellationToken);

        queue.Received(1).MarkCompleted(evt.TenantId, evt.Id);
    }

    [Fact]
    public async Task ProcessItemAsync_WhenRecipientsAlreadyPersisted_SkipsAndMarksCompleted()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();

        await using (var db = CreateDbContext(dbName))
        {
            db.CampaignSnapshots.Add(CreateSnapshot(tenantId, campaignId, recipientsPersisted: true));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var queue = Substitute.For<ICampaignRecipientPersistenceQueue>();
        var redis = Substitute.For<IConnectionMultiplexer>();
        var worker = new CampaignRecipientPersistenceWorker(
            queue,
            CreateScopeFactory(dbName),
            redis,
            NullLogger<CampaignRecipientPersistenceWorker>.Instance);

        var evt = CreateDomainEvent(campaignId, tenantId);

        await worker.ProcessItemAsync(evt, TestContext.Current.CancellationToken);

        queue.Received(1).MarkCompleted(tenantId, campaignId);
    }

    [Fact]
    public async Task ProcessItemAsync_WhenPersistenceFails_LogsErrorAndMarksCompleted()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();

        await using (var db = CreateDbContext(dbName))
        {
            db.CampaignSnapshots.Add(CreateSnapshot(tenantId, campaignId, recipientsPersisted: false));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var queue = Substitute.For<ICampaignRecipientPersistenceQueue>();
        var redis = Substitute.For<IConnectionMultiplexer>();
        var worker = new CampaignRecipientPersistenceWorker(
            queue,
            CreateScopeFactory(dbName),
            redis,
            NullLogger<CampaignRecipientPersistenceWorker>.Instance);

        var evt = CreateDomainEvent(campaignId, tenantId);

        // InMemory DbContext does not support relational OpenConnectionAsync; worker must catch and mark completed.
        await worker.ProcessItemAsync(evt, TestContext.Current.CancellationToken);

        queue.Received(1).MarkCompleted(tenantId, campaignId);
    }

    [Fact]
    public void TryParseContact_ValidatesJsonAndContactId()
    {
        var validId = Guid.NewGuid();
        var validJson = JsonSerializer.Serialize(new ContactSearchDocument
        {
            Id = validId,
            TenantId = Guid.NewGuid(),
            Email = "alice@example.com",
            FirstName = "Alice",
            CreatedAt = DateTime.UtcNow
        });

        var emptyIdJson = JsonSerializer.Serialize(new ContactSearchDocument
        {
            Id = Guid.Empty,
            TenantId = Guid.NewGuid(),
            Email = "empty@example.com",
            FirstName = "Empty",
            CreatedAt = DateTime.UtcNow
        });

        CampaignRecipientPersistenceWorker.TryParseContact(validJson)!.Id.Should().Be(validId);
        CampaignRecipientPersistenceWorker.TryParseContact(emptyIdJson).Should().BeNull();
        CampaignRecipientPersistenceWorker.TryParseContact("   ").Should().BeNull();
        CampaignRecipientPersistenceWorker.TryParseContact(RedisValue.Null).Should().BeNull();
    }

    [Fact]
    public async Task ExecuteAsync_ProcessesEnqueuedEventAndStopsCleanly()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();

        await using (var db = CreateDbContext(dbName))
        {
            db.CampaignSnapshots.Add(CreateSnapshot(tenantId, campaignId, recipientsPersisted: true));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var queue = new CampaignRecipientPersistenceQueue();
        var redis = Substitute.For<IConnectionMultiplexer>();
        var worker = new CampaignRecipientPersistenceWorker(
            queue,
            CreateScopeFactory(dbName),
            redis,
            NullLogger<CampaignRecipientPersistenceWorker>.Instance);

        var evt = CreateDomainEvent(campaignId, tenantId);
        await queue.EnqueueAsync(evt, TestContext.Current.CancellationToken);

        await worker.StartAsync(TestContext.Current.CancellationToken);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        await worker.StopAsync(TestContext.Current.CancellationToken);

        // After MarkCompleted, the same event can be re-enqueued without being deduplicated.
        await queue.EnqueueAsync(evt, TestContext.Current.CancellationToken);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await using var enumerator = queue.DequeueAllAsync(cts.Token).GetAsyncEnumerator(cts.Token);
        (await enumerator.MoveNextAsync()).Should().BeTrue();
        enumerator.Current.Should().Be(evt);
    }

    private static CampaignStartedDomainEvent CreateDomainEvent(Guid campaignId, Guid tenantId) =>
        new(
            campaignId,
            tenantId,
            "meta-key",
            "contacts-key",
            "pending-key",
            "segment-key",
            "template-key",
            "links-key");

    private static CampaignSnapshot CreateSnapshot(Guid tenantId, Guid campaignId, bool recipientsPersisted) =>
        new()
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CampaignId = campaignId,
            CampaignName = "Test",
            FromName = "InboxHero",
            FromEmail = "hello@inboxhero.io",
            Subject = "Subject",
            SegmentId = Guid.NewGuid(),
            SegmentName = "All",
            SegmentCriteriaJson = "{}",
            TemplateId = Guid.NewGuid(),
            HtmlTemplate = "<p>Hi</p>",
            RecipientCount = recipientsPersisted ? 10 : 0,
            RecipientsPersisted = recipientsPersisted,
            CreatedAt = DateTimeOffset.UtcNow
        };
}
