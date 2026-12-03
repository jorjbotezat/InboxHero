using System.Text.Json.Serialization;

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace InboxHero.SegmentationService.Tests.Infrastructure.AI;

public sealed class SegmentPromptVectorSeedInitializerTests
{
    private static readonly JsonSerializerOptions CriteriaJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task EnsureInitializedAsync_SeedsEightCuratedGlobalExamples_OnEmptyDatabase()
    {
        await using var db = CreateInMemoryDbContext();
        var generator = CreateDeterministicEmbeddingGenerator();

        await SegmentPromptVectorSeedInitializer.EnsureInitializedAsync(
            db, generator, NullLogger.Instance, TestContext.Current.CancellationToken);

        var rows = await db.SegmentPromptVectors.ToListAsync(TestContext.Current.CancellationToken);
        rows.Should().HaveCount(8);
        rows.Should().OnlyContain(r => r.TenantId == null && r.IsUserConfirmed);
        rows.Should().OnlyContain(r => !string.IsNullOrWhiteSpace(r.NormalizedPrompt) && !string.IsNullOrWhiteSpace(r.PromptText));

        var nestedSeed = rows.Single(r => r.PromptText.Contains("Acme or Globex", StringComparison.Ordinal));
        var parsedNested = JsonSerializer.Deserialize<Criteria>(nestedSeed.CriteriaJson, CriteriaJsonOptions);
        parsedNested.Should().NotBeNull();
        parsedNested.SegmentOperation.Should().Be(SegmentOperation.And);
        parsedNested.SubCriteria.Should().HaveCount(2);
        parsedNested.SubCriteria[0].SegmentOperation.Should().Be(SegmentOperation.Or);
        parsedNested.SubCriteria[1].Operation.Should().Be(CriteriaOperation.HasOpenedCampaign);
        parsedNested.SubCriteria[1].Value.Should().Be("<EXAMPLE_CAMPAIGN_ID>");

        var linkSeed = rows.Single(r => r.PromptText.Contains("pricing link", StringComparison.Ordinal));
        var parsedLink = JsonSerializer.Deserialize<Criteria>(linkSeed.CriteriaJson, CriteriaJsonOptions);
        parsedLink!.SubCriteria![0].Operation.Should().Be(CriteriaOperation.HasClickedSpecificLink);
        parsedLink.SubCriteria[0].Value.Should().Be("<EXAMPLE_CAMPAIGN_ID>:<EXAMPLE_LINK_ID>");
    }

    [Fact]
    public async Task EnsureInitializedAsync_IsIdempotent_WhenGlobalSeedsAlreadyExist()
    {
        await using var db = CreateInMemoryDbContext();
        var generator = CreateDeterministicEmbeddingGenerator();

        await SegmentPromptVectorSeedInitializer.EnsureInitializedAsync(
            db, generator, NullLogger.Instance, TestContext.Current.CancellationToken);
        await SegmentPromptVectorSeedInitializer.EnsureInitializedAsync(
            db, generator, NullLogger.Instance, TestContext.Current.CancellationToken);

        var count = await db.SegmentPromptVectors.CountAsync(TestContext.Current.CancellationToken);
        count.Should().Be(8);
        await generator.Received(1).GenerateAsync(
            Arg.Any<IEnumerable<string>>(),
            Arg.Any<EmbeddingGenerationOptions?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EnsureInitializedAsync_FallsBackToDeterministicVectors_WhenEmbeddingGeneratorThrows()
    {
        await using var db = CreateInMemoryDbContext();
        var generator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        generator
            .GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Gemini embedding quota exceeded"));

        await SegmentPromptVectorSeedInitializer.EnsureInitializedAsync(
            db, generator, NullLogger.Instance, TestContext.Current.CancellationToken);

        var rows = await db.SegmentPromptVectors.ToListAsync(TestContext.Current.CancellationToken);
        rows.Should().HaveCount(8);
        rows.Should().OnlyContain(r => r.Embedding.ToArray().Length == DeterministicEmbeddingHelper.DefaultDimensions);
    }

    [Fact]
    public async Task EnsureInitializedAsync_FallsBackToDeterministicVectors_WhenGeneratorReturnsWrongCount()
    {
        await using var db = CreateInMemoryDbContext();
        var generator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        generator
            .GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new GeneratedEmbeddings<Embedding<float>>([])));

        await SegmentPromptVectorSeedInitializer.EnsureInitializedAsync(
            db, generator, NullLogger.Instance, TestContext.Current.CancellationToken);

        var rows = await db.SegmentPromptVectors.ToListAsync(TestContext.Current.CancellationToken);
        rows.Should().HaveCount(8);
    }

    [Fact]
    public void SegmentationVectorDbContext_NpgsqlModel_ConfiguresVectorJsonbAndHnswIndex()
    {
        var options = new DbContextOptionsBuilder<SegmentationVectorDbContext>()
            .UseNpgsql("Host=localhost;Database=segmentation_vectors;Username=postgres;Password=postgres", o => o.UseVector())
            .Options;

        using var db = new SegmentationVectorDbContext(options);
        var entity = db.Model.FindEntityType(typeof(SegmentPromptVector))!;

        entity.GetTableName().Should().Be("SegmentPromptVectors");
        entity.FindProperty(nameof(SegmentPromptVector.NormalizedPrompt))!.GetMaxLength().Should().Be(1000);
        entity.FindProperty(nameof(SegmentPromptVector.PromptText))!.GetMaxLength().Should().Be(1000);
        entity.FindProperty(nameof(SegmentPromptVector.CriteriaJson))!.GetColumnType().Should().Be("jsonb");
        entity.FindProperty(nameof(SegmentPromptVector.Embedding))!.GetColumnType().Should().Be("vector(768)");

        var hnswIndex = entity.GetIndexes()
            .SingleOrDefault(i => i.GetDatabaseName() == "IX_SegmentPromptVectors_Embedding");
        hnswIndex.Should().NotBeNull();
        hnswIndex.GetMethod().Should().Be("hnsw");

        entity.GetIndexes()
            .Should().Contain(i => i.GetDatabaseName() == "IX_SegmentPromptVectors_TenantId_NormalizedPrompt");

        var designModel = db.GetService<IDesignTimeModel>().Model;
        var designHnswIndex = designModel.FindEntityType(typeof(SegmentPromptVector))!
            .GetIndexes()
            .Single(i => i.GetDatabaseName() == "IX_SegmentPromptVectors_Embedding");
        designHnswIndex.GetOperators().Should().Contain("vector_cosine_ops");
        designModel.GetPostgresExtensions().Should().Contain(e => e.Name == "vector");
    }

    private static SegmentationVectorDbContext CreateInMemoryDbContext(string? dbName = null)
    {
        var options = new DbContextOptionsBuilder<SegmentationVectorDbContext>()
            .UseInMemoryDatabase(dbName ?? $"SegVecSeed_{Guid.NewGuid():N}")
            .Options;

        return new SegmentationVectorDbContext(options);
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
}
