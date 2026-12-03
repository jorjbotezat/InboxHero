using System.Text.Json.Serialization;

namespace InboxHero.SegmentationService.Tests.Infrastructure.AI;

public sealed class SegmentPromptMemoryServiceTests
{
    private static readonly JsonSerializerOptions CriteriaJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task GetFewShotExamplesAsync_EnforcesTenantIsolation_WhileReturningGlobalSeeds()
    {
        await using var db = CreateDbContext();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var prompt = "Contacts at Acme Corp";
        var vector = new Vector(DeterministicEmbeddingHelper.GenerateDeterministicVector(prompt));

        db.SegmentPromptVectors.Add(CreateVectorRow(null, prompt, CreateCompanyCriteria("Acme Corp"), vector));
        db.SegmentPromptVectors.Add(CreateVectorRow(tenantB, "Tenant B secret prompt", CreateCompanyCriteria("SecretCo"), vector));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var service = CreateService(db);
        var results = await service.GetFewShotExamplesAsync(tenantA, vector, maxExamples: 3, TestContext.Current.CancellationToken);

        results.Should().ContainSingle();
        results[0].PromptText.Should().Be(prompt);
        results[0].IsTenantSpecific.Should().BeFalse();
        results.Should().NotContain(r => r.PromptText == "Tenant B secret prompt");
    }

    [Fact]
    public async Task GetFewShotExamplesAsync_PrioritizesTenantConfirmedMatch_OverHigherSimilarityGlobalSeed()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();

        var queryArr = CreateUnitVector(0);
        var globalArr = CreateBlendedVector(0, 1, 0.99f, 0.14f); // ~0.99 cosine similarity
        var tenantArr = CreateBlendedVector(0, 2, 0.65f, 0.76f); // ~0.65 cosine similarity (>= 0.45)

        db.SegmentPromptVectors.Add(CreateVectorRow(null, "Global seed prompt", CreateCompanyCriteria("GlobalCo"), new Vector(globalArr)));
        db.SegmentPromptVectors.Add(CreateVectorRow(tenantId, "Tenant confirmed prompt", CreateCompanyCriteria("TenantCo"), new Vector(tenantArr)));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var service = CreateService(db);
        var results = await service.GetFewShotExamplesAsync(tenantId, new Vector(queryArr), maxExamples: 2, TestContext.Current.CancellationToken);

        results.Should().HaveCount(2);
        results[0].PromptText.Should().Be("Tenant confirmed prompt");
        results[0].IsTenantSpecific.Should().BeTrue();
        results[1].PromptText.Should().Be("Global seed prompt");
        results[1].IsTenantSpecific.Should().BeFalse();
    }

    [Fact]
    public async Task GetFewShotExamplesAsync_IgnoresUnconfirmedAndLowSimilarityRows()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var queryVector = new Vector(CreateUnitVector(0));
        var orthogonalVector = new Vector(CreateUnitVector(1));

        db.SegmentPromptVectors.Add(CreateVectorRow(tenantId, "Unconfirmed prompt", CreateCompanyCriteria("Acme"), queryVector, isConfirmed: false));
        db.SegmentPromptVectors.Add(CreateVectorRow(tenantId, "Low similarity prompt", CreateCompanyCriteria("Beta"), orthogonalVector, isConfirmed: true));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var service = CreateService(db);
        var results = await service.GetFewShotExamplesAsync(tenantId, queryVector, maxExamples: 3, TestContext.Current.CancellationToken);

        results.Should().BeEmpty();
    }

    [Fact]
    public async Task GetFewShotExamplesAsync_SanitizesHistoricalEngagementGuids_IncludingNestedSubGroups()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId1 = Guid.NewGuid().ToString();
        var campaignId2 = Guid.NewGuid().ToString();
        var linkId1 = Guid.NewGuid().ToString();
        var linkId2 = Guid.NewGuid().ToString();

        var complexCriteria = new Criteria(
            segmentOperation: SegmentOperation.And,
            subCriteria:
            [
                new Criteria(field: "id", value: campaignId1, operation: CriteriaOperation.HasOpenedCampaign),
                new Criteria(
                    segmentOperation: SegmentOperation.Or,
                    subCriteria:
                    [
                        new Criteria(field: "id", value: campaignId1, operation: CriteriaOperation.HasNotOpenedCampaign),
                        new Criteria(field: "id", value: campaignId2, operation: CriteriaOperation.HasClickedLink),
                        new Criteria(field: "id", value: campaignId2, operation: CriteriaOperation.HasNotClickedLink),
                        new Criteria(field: "id", value: campaignId2, operation: CriteriaOperation.HasFailedCampaignDelivery)
                    ]),
                new Criteria(
                    segmentOperation: SegmentOperation.And,
                    subCriteria:
                    [
                        new Criteria(field: "id", value: $"{campaignId1}:{linkId1}", operation: CriteriaOperation.HasClickedSpecificLink),
                        new Criteria(field: "id", value: $"{campaignId2}:{linkId2}", operation: CriteriaOperation.HasNotClickedSpecificLink),
                        new Criteria(field: "company", value: "Acme Corp", operation: CriteriaOperation.Equals)
                    ])
            ]);

        var vector = new Vector(CreateUnitVector(0));
        db.SegmentPromptVectors.Add(CreateVectorRow(tenantId, "Complex engagement prompt", complexCriteria, vector));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var service = CreateService(db);
        var results = await service.GetFewShotExamplesAsync(tenantId, vector, maxExamples: 3, TestContext.Current.CancellationToken);

        results.Should().ContainSingle();
        var json = results[0].SanitizedCriteriaJson;
        json.Should().NotContain(campaignId1);
        json.Should().NotContain(campaignId2);
        json.Should().NotContain(linkId1);
        json.Should().NotContain(linkId2);

        var parsed = JsonSerializer.Deserialize<Criteria>(json, CriteriaJsonOptions);
        parsed.Should().NotBeNull();
        parsed.SubCriteria.Should().HaveCount(3);
        parsed.SubCriteria[0].Value.Should().Be("<EXAMPLE_CAMPAIGN_ID>");
        parsed.SubCriteria[1].SubCriteria.Should().OnlyContain(c => c.Value == "<EXAMPLE_CAMPAIGN_ID>");
        parsed.SubCriteria[2].SubCriteria![0].Value.Should().Be("<EXAMPLE_CAMPAIGN_ID>:<EXAMPLE_LINK_ID>");
        parsed.SubCriteria[2].SubCriteria![1].Value.Should().Be("<EXAMPLE_CAMPAIGN_ID>:<EXAMPLE_LINK_ID>");
        parsed.SubCriteria[2].SubCriteria![2].Value.Should().Be("Acme Corp");
    }

    [Fact]
    public async Task GetFewShotExamplesAsync_ClampsMaxExamples_AndSwallowsDatabaseExceptions()
    {
        await using var db = CreateDbContext();
        var vector = new Vector(CreateUnitVector(0));

        for (var i = 0; i < 6; i++)
        {
            db.SegmentPromptVectors.Add(CreateVectorRow(null, $"Seed {i}", CreateCompanyCriteria($"Co{i}"), vector));
        }

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var service = CreateService(db);
        var maxClamped = await service.GetFewShotExamplesAsync(Guid.NewGuid(), vector, maxExamples: 10, TestContext.Current.CancellationToken);
        var minClamped = await service.GetFewShotExamplesAsync(Guid.NewGuid(), vector, maxExamples: 0, TestContext.Current.CancellationToken);

        maxClamped.Should().HaveCount(5);
        minClamped.Should().HaveCount(1);

        await db.DisposeAsync();
        var failedResult = await service.GetFewShotExamplesAsync(Guid.NewGuid(), vector, maxExamples: 3, TestContext.Current.CancellationToken);
        failedResult.Should().BeEmpty();
    }

    [Fact]
    public async Task LearnConfirmedPromptAsync_InsertsNewAndUpdatesExistingNormalizedPrompt()
    {
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var service = CreateService(db);

        await service.LearnConfirmedPromptAsync(
            tenantId,
            "  Contacts in VIP Tier  ",
            CreateCompanyCriteria("VIP Corp"),
            TestContext.Current.CancellationToken);

        var firstRows = await db.SegmentPromptVectors.Where(v => v.TenantId == tenantId).ToListAsync(TestContext.Current.CancellationToken);
        firstRows.Should().ContainSingle();
        firstRows[0].NormalizedPrompt.Should().Be("contacts in vip tier");
        firstRows[0].PromptText.Should().Be("Contacts in VIP Tier");
        firstRows[0].IsUserConfirmed.Should().BeTrue();
        firstRows[0].CriteriaJson.Should().Contain("VIP Corp");

        await service.LearnConfirmedPromptAsync(
            tenantId,
            "Contacts in VIP-Tier",
            CreateCompanyCriteria("Updated VIP Corp"),
            TestContext.Current.CancellationToken);

        var updatedRows = await db.SegmentPromptVectors.Where(v => v.TenantId == tenantId).ToListAsync(TestContext.Current.CancellationToken);
        updatedRows.Should().ContainSingle();
        updatedRows[0].PromptText.Should().Be("Contacts in VIP-Tier");
        updatedRows[0].CriteriaJson.Should().Contain("Updated VIP Corp");
        updatedRows[0].IsUserConfirmed.Should().BeTrue();
    }

    [Fact]
    public async Task LearnConfirmedPromptAsync_HandlesInvalidInputsAndExceptionsGracefully()
    {
        await using var db = CreateDbContext();
        var generator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        generator
            .GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Embedding service offline"));

        var service = CreateService(db, generator);
        var tenantId = Guid.NewGuid();

        await service.LearnConfirmedPromptAsync(Guid.Empty, "Valid prompt", CreateCompanyCriteria("Acme"), TestContext.Current.CancellationToken);
        await service.LearnConfirmedPromptAsync(tenantId, "   ", CreateCompanyCriteria("Acme"), TestContext.Current.CancellationToken);
        (await db.SegmentPromptVectors.CountAsync(TestContext.Current.CancellationToken)).Should().Be(0);

        await service.LearnConfirmedPromptAsync(tenantId, "Fallback embedding prompt", CreateCompanyCriteria("Acme"), TestContext.Current.CancellationToken);
        (await db.SegmentPromptVectors.CountAsync(TestContext.Current.CancellationToken)).Should().Be(1);

        await db.DisposeAsync();
        await service.LearnConfirmedPromptAsync(tenantId, "After dispose", CreateCompanyCriteria("Acme"), TestContext.Current.CancellationToken);
    }

    private static SegmentationVectorDbContext CreateDbContext(string? dbName = null)
    {
        var options = new DbContextOptionsBuilder<SegmentationVectorDbContext>()
            .UseInMemoryDatabase(dbName ?? $"SegVecMemory_{Guid.NewGuid():N}")
            .Options;

        return new SegmentationVectorDbContext(options);
    }

    private static SegmentPromptMemoryService CreateService(
        SegmentationVectorDbContext db,
        IEmbeddingGenerator<string, Embedding<float>>? generator = null)
    {
        generator ??= CreateDeterministicEmbeddingGenerator();
        return new SegmentPromptMemoryService(db, generator, NullLogger<SegmentPromptMemoryService>.Instance);
    }

    private static IEmbeddingGenerator<string, Embedding<float>> CreateDeterministicEmbeddingGenerator()
    {
        var generator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        generator
            .GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var values = callInfo.Arg<IEnumerable<string>>().ToList();
                var embeddings = values
                    .Select(v => new Embedding<float>(DeterministicEmbeddingHelper.GenerateDeterministicVector(v)))
                    .ToList();
                return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(embeddings));
            });

        return generator;
    }

    private static SegmentPromptVector CreateVectorRow(
        Guid? tenantId,
        string promptText,
        Criteria criteria,
        Vector embedding,
        bool isConfirmed = true) =>
        new()
        {
            TenantId = tenantId,
            NormalizedPrompt = DeterministicEmbeddingHelper.NormalizeHeaderText(promptText),
            PromptText = promptText,
            CriteriaJson = JsonSerializer.Serialize(criteria, CriteriaJsonOptions),
            Embedding = embedding,
            IsUserConfirmed = isConfirmed,
            UpdatedAt = DateTimeOffset.UtcNow
        };

    private static Criteria CreateCompanyCriteria(string company) =>
        new(
            segmentOperation: SegmentOperation.And,
            subCriteria: [new Criteria(field: "company", value: company, operation: CriteriaOperation.Equals)]);

    private static float[] CreateUnitVector(int index)
    {
        var vector = new float[DeterministicEmbeddingHelper.DefaultDimensions];
        vector[index] = 1f;
        return vector;
    }

    private static float[] CreateBlendedVector(int indexA, int indexB, float weightA, float weightB)
    {
        var vector = new float[DeterministicEmbeddingHelper.DefaultDimensions];
        vector[indexA] = weightA;
        vector[indexB] = weightB;
        DeterministicEmbeddingHelper.NormalizeInPlace(vector);
        return vector;
    }
}
