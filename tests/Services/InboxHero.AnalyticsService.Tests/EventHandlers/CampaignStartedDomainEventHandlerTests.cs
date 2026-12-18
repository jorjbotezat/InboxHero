namespace InboxHero.AnalyticsService.Tests.EventHandlers;

public sealed class CampaignStartedDomainEventHandlerTests
{
    private static AnalyticsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AnalyticsDbContext(options);
    }

    [Fact]
    public async Task Handle_PersistsSnapshotWithEmbeddingFromGenerator_AndEnqueuesRecipientPersistence()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var linkId = Guid.NewGuid();

        var redisDb = CreateMockRedisDb(
            tenantId,
            linkId,
            "https://acme.com/pricing?utm_source=test",
            "Spring Launch",
            "Big News");

        var redis = Substitute.For<IConnectionMultiplexer>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(redisDb);

        var trackingCache = Substitute.For<ITrackingMetadataCache>();
        var queue = Substitute.For<ICampaignRecipientPersistenceQueue>();

        var expectedVector = Enumerable.Range(0, DeterministicEmbeddingHelper.DefaultDimensions)
            .Select(i => 0.002f * (i + 1))
            .ToArray();

        string? capturedEmbeddingInput = null;
        var generator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        generator.GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                capturedEmbeddingInput = callInfo.ArgAt<IEnumerable<string>>(0).First();
                GeneratedEmbeddings<Embedding<float>> embeddings = [new Embedding<float>(expectedVector)];
                return embeddings;
            });

        var handler = new CampaignStartedDomainEventHandler(
            db,
            redis,
            trackingCache,
            queue,
            NullLogger<CampaignStartedDomainEventHandler>.Instance,
            generator);

        var domainEvent = CreateDomainEvent(campaignId, tenantId);

        await handler.Handle(domainEvent, TestContext.Current.CancellationToken);

        capturedEmbeddingInput.Should().Be("Spring Launch Big News acme.com pricing");

        var snapshot = await db.CampaignSnapshots
            .SingleAsync(s => s.CampaignId == campaignId && s.TenantId == tenantId, TestContext.Current.CancellationToken);
        snapshot.Embedding.Should().NotBeNull();
        snapshot.Embedding.ToArray().Should().Equal(expectedVector);
        snapshot.RecipientCount.Should().Be(0);
        snapshot.RecipientsPersisted.Should().BeFalse();

        await trackingCache.Received(1).SetCampaignTenantIdAsync(campaignId, tenantId, Arg.Any<CancellationToken>());
        await trackingCache.Received(1).SetLinkInfoAsync(
            Arg.Is<CachedLinkInfo>(l => l.LinkId == linkId && l.CampaignId == campaignId && l.TenantId == tenantId),
            Arg.Any<CancellationToken>());
        await queue.Received(1).EnqueueAsync(domainEvent, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_WithoutEmbeddingGenerator_PopulatesDeterministicEmbedding()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var linkId = Guid.NewGuid();

        var redisDb = CreateMockRedisDb(
            tenantId,
            linkId,
            "https://acme.com/demo",
            "Autumn Demo",
            "Book a Call");

        var redis = Substitute.For<IConnectionMultiplexer>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(redisDb);

        var queue = Substitute.For<ICampaignRecipientPersistenceQueue>();

        var handler = new CampaignStartedDomainEventHandler(
            db,
            redis,
            Substitute.For<ITrackingMetadataCache>(),
            queue,
            NullLogger<CampaignStartedDomainEventHandler>.Instance);

        var domainEvent = CreateDomainEvent(campaignId, tenantId);

        await handler.Handle(domainEvent, TestContext.Current.CancellationToken);

        var expected = DeterministicEmbeddingHelper.GenerateDeterministicVector("Autumn Demo Book a Call acme.com demo");
        var snapshot = await db.CampaignSnapshots
            .SingleAsync(s => s.CampaignId == campaignId && s.TenantId == tenantId, TestContext.Current.CancellationToken);
        snapshot.Embedding.Should().NotBeNull();
        snapshot.Embedding.ToArray().Should().Equal(expected);
        await queue.Received(1).EnqueueAsync(domainEvent, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_WhenSnapshotExistsAndRecipientsPersisted_SkipsWithoutEnqueuing()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();

        db.CampaignSnapshots.Add(CreateSnapshot(tenantId, campaignId, recipientsPersisted: true));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var redis = Substitute.For<IConnectionMultiplexer>();
        var trackingCache = Substitute.For<ITrackingMetadataCache>();
        var queue = Substitute.For<ICampaignRecipientPersistenceQueue>();

        var handler = new CampaignStartedDomainEventHandler(
            db,
            redis,
            trackingCache,
            queue,
            NullLogger<CampaignStartedDomainEventHandler>.Instance);

        var domainEvent = CreateDomainEvent(campaignId, tenantId);

        await handler.Handle(domainEvent, TestContext.Current.CancellationToken);

        await trackingCache.Received(1).SetCampaignTenantIdAsync(campaignId, tenantId, Arg.Any<CancellationToken>());
        await queue.DidNotReceive().EnqueueAsync(Arg.Any<CampaignStartedDomainEvent>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_WhenSnapshotExistsButRecipientsNotPersisted_ReEnqueuesWithoutDuplicatingSnapshot()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();

        db.CampaignSnapshots.Add(CreateSnapshot(tenantId, campaignId, recipientsPersisted: false));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var redis = Substitute.For<IConnectionMultiplexer>();
        var trackingCache = Substitute.For<ITrackingMetadataCache>();
        var queue = Substitute.For<ICampaignRecipientPersistenceQueue>();

        var handler = new CampaignStartedDomainEventHandler(
            db,
            redis,
            trackingCache,
            queue,
            NullLogger<CampaignStartedDomainEventHandler>.Instance);

        var domainEvent = CreateDomainEvent(campaignId, tenantId);

        await handler.Handle(domainEvent, TestContext.Current.CancellationToken);

        var count = await db.CampaignSnapshots
            .CountAsync(s => s.CampaignId == campaignId && s.TenantId == tenantId, TestContext.Current.CancellationToken);
        count.Should().Be(1);
        await queue.Received(1).EnqueueAsync(domainEvent, Arg.Any<CancellationToken>());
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
            CampaignName = "Existing",
            FromName = "InboxHero",
            FromEmail = "hello@inboxhero.io",
            Subject = "Subject",
            SegmentId = Guid.NewGuid(),
            SegmentName = "All",
            SegmentCriteriaJson = "{}",
            TemplateId = Guid.NewGuid(),
            HtmlTemplate = "<p>Hi</p>",
            RecipientCount = recipientsPersisted ? 100 : 0,
            RecipientsPersisted = recipientsPersisted,
            CreatedAt = DateTimeOffset.UtcNow
        };

    private static IDatabase CreateMockRedisDb(
        Guid tenantId,
        Guid linkId,
        string url,
        string campaignName,
        string subject)
    {
        var linksJson = JsonSerializer.Serialize(new[]
        {
            new { linkId, originalUrl = url, position = 0 }
        });
        var metaJson = JsonSerializer.Serialize(new CachedCampaignMetadata
        {
            Name = campaignName,
            FromName = "InboxHero",
            FromEmail = "hello@inboxhero.io",
            Subject = subject
        });
        var segmentJson = JsonSerializer.Serialize(new CachedSegment
        {
            SegmentId = Guid.NewGuid().ToString(),
            TenantId = tenantId.ToString(),
            Name = "Active",
            CriteriaJson = "{}"
        });
        var templateJson = JsonSerializer.Serialize(new CachedCampaignTemplate
        {
            TemplateId = Guid.NewGuid(),
            HtmlTemplate = "<p>Hello</p>"
        });

        var redisDb = Substitute.For<IDatabase>();
        redisDb.StringGetAsync((RedisKey)"links-key", Arg.Any<CommandFlags>()).Returns((RedisValue)linksJson);
        redisDb.StringGetAsync((RedisKey)"meta-key", Arg.Any<CommandFlags>()).Returns((RedisValue)metaJson);
        redisDb.StringGetAsync((RedisKey)"segment-key", Arg.Any<CommandFlags>()).Returns((RedisValue)segmentJson);
        redisDb.StringGetAsync((RedisKey)"template-key", Arg.Any<CommandFlags>()).Returns((RedisValue)templateJson);
        return redisDb;
    }
}
