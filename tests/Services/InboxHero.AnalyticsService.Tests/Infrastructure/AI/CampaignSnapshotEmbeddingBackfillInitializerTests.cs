namespace InboxHero.AnalyticsService.Tests.Infrastructure.AI;

public sealed class CampaignSnapshotEmbeddingBackfillInitializerTests
{
    private static AnalyticsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AnalyticsDbContext(options);
    }

    [Fact]
    public async Task BackfillMissingEmbeddingsAsync_WhenNoMissingSnapshots_DoesNotCallEmbeddingGenerator()
    {
        await using var db = CreateDbContext();
        var generator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();

        await CampaignSnapshotEmbeddingBackfillInitializer.BackfillMissingEmbeddingsAsync(
            db,
            generator,
            NullLogger<CampaignSnapshotEmbeddingBackfillInitializerTests>.Instance,
            TestContext.Current.CancellationToken);

        await generator.DidNotReceive().GenerateAsync(
            Arg.Any<IEnumerable<string>>(),
            Arg.Any<EmbeddingGenerationOptions?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task BackfillMissingEmbeddingsAsync_BackfillsNullSnapshotsWithLinks_AndLeavesExistingUntouched()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var missingCampaignId = Guid.NewGuid();
        var existingCampaignId = Guid.NewGuid();
        var existingVector = new Vector(DeterministicEmbeddingHelper.GenerateDeterministicVector("existing"));

        db.CampaignSnapshots.AddRange(
            CreateSnapshot(tenantId, missingCampaignId, "Pricing Push", "Upgrade Now", embedding: null),
            CreateSnapshot(tenantId, existingCampaignId, "Old Campaign", "Already Embedded", embedding: existingVector));

        db.CampaignLinks.AddRange(
            new CampaignLink(Guid.NewGuid(), tenantId, missingCampaignId, "https://acme.com/pricing?utm=1", 0),
            new CampaignLink(Guid.NewGuid(), Guid.NewGuid(), missingCampaignId, "https://other-tenant.com/secret", 0));

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var generatedVector = Enumerable.Range(0, DeterministicEmbeddingHelper.DefaultDimensions)
            .Select(i => 0.01f + i * 0.0001f)
            .ToArray();

        List<string> capturedInputs = [];
        var generator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        generator.GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                capturedInputs = [.. callInfo.ArgAt<IEnumerable<string>>(0)];
                GeneratedEmbeddings<Embedding<float>> embeddings = [new Embedding<float>(generatedVector)];
                return embeddings;
            });

        await CampaignSnapshotEmbeddingBackfillInitializer.BackfillMissingEmbeddingsAsync(
            db,
            generator,
            NullLogger<CampaignSnapshotEmbeddingBackfillInitializerTests>.Instance,
            TestContext.Current.CancellationToken);

        capturedInputs.Should().ContainSingle()
            .Which.Should().Be("Pricing Push Upgrade Now acme.com pricing");

        var updatedMissing = await db.CampaignSnapshots
            .SingleAsync(s => s.CampaignId == missingCampaignId, TestContext.Current.CancellationToken);
        updatedMissing.Embedding.Should().NotBeNull();
        updatedMissing.Embedding.ToArray().Should().Equal(generatedVector);

        var untouched = await db.CampaignSnapshots
            .SingleAsync(s => s.CampaignId == existingCampaignId, TestContext.Current.CancellationToken);
        untouched.Embedding!.ToArray().Should().Equal(existingVector.ToArray());
    }

    [Fact]
    public async Task BackfillMissingEmbeddingsAsync_WhenGeneratorThrows_FallsBackToDeterministicVectors()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();

        db.CampaignSnapshots.Add(CreateSnapshot(tenantId, campaignId, "Spring Sale", "50% Off", embedding: null));
        db.CampaignLinks.Add(new CampaignLink(Guid.NewGuid(), tenantId, campaignId, "https://acme.com/sale", 0));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var generator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        generator.GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("API error"));

        await CampaignSnapshotEmbeddingBackfillInitializer.BackfillMissingEmbeddingsAsync(
            db,
            generator,
            NullLogger<CampaignSnapshotEmbeddingBackfillInitializerTests>.Instance,
            TestContext.Current.CancellationToken);

        var expectedText = CampaignTargetEmbeddingTextBuilder.Build("Spring Sale", "50% Off", ["https://acme.com/sale"]);
        var expectedVector = DeterministicEmbeddingHelper.GenerateDeterministicVector(expectedText);

        var updated = await db.CampaignSnapshots
            .SingleAsync(s => s.CampaignId == campaignId, TestContext.Current.CancellationToken);
        updated.Embedding.Should().NotBeNull();
        updated.Embedding.ToArray().Should().Equal(expectedVector);
    }

    [Fact]
    public async Task BackfillMissingEmbeddingsAsync_WhenGeneratorReturnsWrongCount_FallsBackToDeterministicVectors()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();

        db.CampaignSnapshots.Add(CreateSnapshot(tenantId, campaignId, "Digest", "Weekly News", embedding: null));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        GeneratedEmbeddings<Embedding<float>> emptyEmbeddings = [];
        var generator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        generator.GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(emptyEmbeddings);

        await CampaignSnapshotEmbeddingBackfillInitializer.BackfillMissingEmbeddingsAsync(
            db,
            generator,
            NullLogger<CampaignSnapshotEmbeddingBackfillInitializerTests>.Instance,
            TestContext.Current.CancellationToken);

        var expectedVector = DeterministicEmbeddingHelper.GenerateDeterministicVector("Digest Weekly News");
        var updated = await db.CampaignSnapshots
            .SingleAsync(s => s.CampaignId == campaignId, TestContext.Current.CancellationToken);
        updated.Embedding.Should().NotBeNull();
        updated.Embedding.ToArray().Should().Equal(expectedVector);
    }

    private static CampaignSnapshot CreateSnapshot(
        Guid tenantId,
        Guid campaignId,
        string name,
        string subject,
        Vector? embedding) =>
        new()
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CampaignId = campaignId,
            CampaignName = name,
            FromName = "InboxHero",
            FromEmail = "hello@inboxhero.io",
            Subject = subject,
            SegmentId = Guid.NewGuid(),
            SegmentName = "All",
            SegmentCriteriaJson = "{}",
            TemplateId = Guid.NewGuid(),
            HtmlTemplate = "<p>Hi</p>",
            RecipientCount = 5,
            CreatedAt = DateTimeOffset.UtcNow,
            Embedding = embedding
        };
}
