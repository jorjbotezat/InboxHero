namespace InboxHero.SegmentationService.Infrastructure.AI;

public static class SegmentPromptVectorSeedInitializer
{
    private static readonly JsonSerializerOptions CriteriaJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public static async Task EnsureInitializedAsync(
        SegmentationVectorDbContext dbContext,
        IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (dbContext.Database.IsNpgsql())
        {
            await dbContext.Database.ExecuteSqlRawAsync("CREATE EXTENSION IF NOT EXISTS vector;", cancellationToken);
        }

        await dbContext.Database.EnsureCreatedAsync(cancellationToken);

        var hasGlobalSeeds = await dbContext.SegmentPromptVectors
            .AnyAsync(v => v.TenantId == null, cancellationToken);

        if (hasGlobalSeeds)
        {
            return;
        }

        var seeds = CreateGlobalSeeds();
        var prompts = seeds.Select(s => s.Prompt).ToList();
        var vectors = await GenerateEmbeddingsSafeAsync(embeddingGenerator, prompts, logger, cancellationToken);

        for (var i = 0; i < seeds.Length; i++)
        {
            dbContext.SegmentPromptVectors.Add(BuildSeedEntity(seeds[i].Prompt, seeds[i].Criteria, vectors[i]));
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Seeded {Count} global segment prompt vectors.", seeds.Length);
    }

    private static async Task<List<Vector>> GenerateEmbeddingsSafeAsync(
        IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
        List<string> prompts,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        try
        {
            var generated = await embeddingGenerator.GenerateAsync(prompts, cancellationToken: cancellationToken);
            if (generated.Count == prompts.Count)
            {
                return [.. generated.Select(e => new Vector(e.Vector.ToArray()))];
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Embedding generator failed during segment seed initialization; falling back to deterministic vectors.");
        }

        return [.. prompts.Select(p => new Vector(DeterministicEmbeddingHelper.GenerateDeterministicVector(p)))];
    }

    private static SegmentPromptVector BuildSeedEntity(string prompt, Criteria criteria, Vector embedding) =>
        new()
        {
            TenantId = null,
            NormalizedPrompt = DeterministicEmbeddingHelper.NormalizeHeaderText(prompt),
            PromptText = prompt,
            CriteriaJson = JsonSerializer.Serialize(criteria, CriteriaJsonOptions),
            Embedding = embedding,
            IsUserConfirmed = true,
            UpdatedAt = DateTimeOffset.UtcNow
        };

    private static (string Prompt, Criteria Criteria)[] CreateGlobalSeeds() =>
    [
        ("Contacts at Acme Corp", Group(SegmentOperation.And,
            Leaf("company", CriteriaOperation.Equals, "Acme Corp"))),
        ("Engineering leaders with VP or Director job titles", Group(SegmentOperation.Or,
            Leaf("jobTitle", CriteriaOperation.Contains, "VP"),
            Leaf("jobTitle", CriteriaOperation.Contains, "Director"))),
        ("Customers in Germany or Austria", Group(SegmentOperation.Or,
            Leaf("customFields.string.country", CriteriaOperation.Equals, "Germany"),
            Leaf("customFields.string.country", CriteriaOperation.Equals, "Austria"))),
        ("High-value customers with lifetime value over 1000", Group(SegmentOperation.And,
            Leaf("customFields.number.lifetime_value", CriteriaOperation.GreaterThan, "1000"))),
        ("Active opted-in subscribers created after 2026-01-01", Group(SegmentOperation.And,
            Leaf("customFields.boolean.is_subscribed", CriteriaOperation.Equals, "true"),
            Leaf("createdAt", CriteriaOperation.GreaterThan, "2026-01-01T00:00:00Z"))),
        ("Contacts who opened the product launch campaign but did not click any link", Group(SegmentOperation.And,
            Leaf("id", CriteriaOperation.HasOpenedCampaign, "<EXAMPLE_CAMPAIGN_ID>"),
            Leaf("id", CriteriaOperation.HasNotClickedLink, "<EXAMPLE_CAMPAIGN_ID>"))),
        ("Contacts who clicked the pricing link in the launch campaign", Group(SegmentOperation.And,
            Leaf("id", CriteriaOperation.HasClickedSpecificLink, "<EXAMPLE_CAMPAIGN_ID>:<EXAMPLE_LINK_ID>"))),
        ("Contacts at Acme or Globex who opened the launch campaign", Group(SegmentOperation.And,
            Group(SegmentOperation.Or,
                Leaf("company", CriteriaOperation.Equals, "Acme"),
                Leaf("company", CriteriaOperation.Equals, "Globex")),
            Leaf("id", CriteriaOperation.HasOpenedCampaign, "<EXAMPLE_CAMPAIGN_ID>")))
    ];

    private static Criteria Group(SegmentOperation operation, params Criteria[] subCriteria) =>
        new(segmentOperation: operation, subCriteria: [.. subCriteria]);

    private static Criteria Leaf(string field, CriteriaOperation operation, string value) =>
        new(field: field, value: value, operation: operation);
}
