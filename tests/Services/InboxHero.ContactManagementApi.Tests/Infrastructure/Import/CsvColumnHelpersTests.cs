namespace InboxHero.ContactManagementApi.Tests.Infrastructure.Import;

public sealed class CsvColumnHelpersTests
{
    private static readonly IReadOnlyDictionary<string, CustomFieldDefinition> EmptyCustomFields =
        new Dictionary<string, CustomFieldDefinition>(StringComparer.OrdinalIgnoreCase);

    private static CsvColumnVectorDbContext CreateVectorDbContext()
    {
        var options = new DbContextOptionsBuilder<CsvColumnVectorDbContext>()
            .UseInMemoryDatabase($"VectorStoreTests_{Guid.NewGuid():N}")
            .Options;

        return new CsvColumnVectorDbContext(options);
    }

    private static IEmbeddingGenerator<string, Embedding<float>> CreateDeterministicGenerator()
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

    [Fact]
    public void HeuristicMapper_InferFieldTypeFromSamples_HandlesEmptyNonFiniteAndMixedValues()
    {
        var emptySamples = new List<IReadOnlyDictionary<string, string>>
        {
            new Dictionary<string, string> { ["col"] = "   " }
        };
        CsvColumnHeuristicMapper.InferFieldTypeFromSamples("col", emptySamples).Should().Be(ContactFieldType.String);

        var nanSamples = new List<IReadOnlyDictionary<string, string>>
        {
            new Dictionary<string, string> { ["score"] = "NaN" }
        };
        CsvColumnHeuristicMapper.InferFieldTypeFromSamples("score", nanSamples).Should().Be(ContactFieldType.String);

        var infSamples = new List<IReadOnlyDictionary<string, string>>
        {
            new Dictionary<string, string> { ["score"] = "Infinity" }
        };
        CsvColumnHeuristicMapper.InferFieldTypeFromSamples("score", infSamples).Should().Be(ContactFieldType.String);
    }

    [Theory]
    [InlineData("123Score", "field_123score")]
    [InlineData("!!!", "field")]
    [InlineData("email", "custom_email")]
    [InlineData("FirstName", "custom_first_name")]
    [InlineData("User - Tier!", "user_tier")]
    public void HeuristicMapper_ToSafeCustomFieldKey_NormalizesEdgeCases(string rawHeader, string expected)
    {
        CsvColumnHeuristicMapper.ToSafeCustomFieldKey(rawHeader).Should().Be(expected);
    }

    [Fact]
    public void HeuristicMapper_ToSafeCustomFieldKey_TruncatesHeadersLongerThan64Chars()
    {
        var longHeader = new string('a', 80);

        var key = CsvColumnHeuristicMapper.ToSafeCustomFieldKey(longHeader);

        key.Length.Should().BeLessThanOrEqualTo(64);
        key.Should().Be(new string('a', 64));
    }

    [Theory]
    [InlineData("First Name", "firstName")]
    [InlineData("Surname", "lastName")]
    [InlineData("Mobile", "phoneNumber")]
    [InlineData("Organization", "company")]
    [InlineData("Occupation", "jobTitle")]
    public void HeuristicMapper_HeuristicMap_MatchesAllStandardFields(string header, string expectedField)
    {
        var result = CsvColumnHeuristicMapper.HeuristicMap(header, [], EmptyCustomFields);

        result.TargetKind.Should().Be(CsvTargetFieldKind.StandardField);
        result.TargetFieldName.Should().Be(expectedField);
    }

    [Fact]
    public void HeuristicMapper_HeuristicMap_MatchesExistingCustomFieldsBySlugAndDisplayName()
    {
        var existing = new Dictionary<string, CustomFieldDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            ["account_tier"] = new("account_tier", "Customer Level", ContactFieldType.String)
        };

        var bySlug = CsvColumnHeuristicMapper.HeuristicMap("Account Tier", [], existing);
        bySlug.TargetKind.Should().Be(CsvTargetFieldKind.ExistingCustomField);
        bySlug.TargetFieldName.Should().Be("account_tier");
        bySlug.Confidence.Should().Be(0.90);

        var byDisplayName = CsvColumnHeuristicMapper.HeuristicMap("Customer Level", [], existing);
        byDisplayName.TargetKind.Should().Be(CsvTargetFieldKind.ExistingCustomField);
        byDisplayName.TargetFieldName.Should().Be("account_tier");
        byDisplayName.Confidence.Should().Be(0.88);
    }

    [Fact]
    public void HeuristicMapper_NormalizeMappingDecision_HandlesIgnoreInvalidStandardAndExistingCustomFields()
    {
        var existing = new Dictionary<string, CustomFieldDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            ["vip_score"] = new("vip_score", "VIP Score", ContactFieldType.Number)
        };

        var ignored = CsvColumnHeuristicMapper.NormalizeMappingDecision(
            "RowId", "1", CsvTargetFieldKind.Ignore, "row_id", null, 1.5, "Skip", [], existing);
        ignored.TargetKind.Should().Be(CsvTargetFieldKind.Ignore);
        ignored.TargetFieldName.Should().BeNull();
        ignored.Confidence.Should().Be(1.0);

        var invalidStandard = CsvColumnHeuristicMapper.NormalizeMappingDecision(
            "VIP Score", "10", CsvTargetFieldKind.StandardField, "vip_score", null, -0.5, "Remap", [], existing);
        invalidStandard.TargetKind.Should().Be(CsvTargetFieldKind.ExistingCustomField);
        invalidStandard.TargetFieldName.Should().Be("vip_score");
        invalidStandard.Confidence.Should().Be(0.0);

        var existingBySanitizedKey = CsvColumnHeuristicMapper.NormalizeMappingDecision(
            "VIP Score", "10", CsvTargetFieldKind.ExistingCustomField, "VIP Score", null, 0.9, "Match", [], existing);
        existingBySanitizedKey.TargetKind.Should().Be(CsvTargetFieldKind.ExistingCustomField);
        existingBySanitizedKey.TargetFieldName.Should().Be("vip_score");

        var missingExistingFallsBackToNew = CsvColumnHeuristicMapper.NormalizeMappingDecision(
            "Is Active",
            "true",
            CsvTargetFieldKind.ExistingCustomField,
            "missing_field",
            null,
            0.8,
            "New",
            [new Dictionary<string, string> { ["Is Active"] = "true" }],
            existing);
        missingExistingFallsBackToNew.TargetKind.Should().Be(CsvTargetFieldKind.NewCustomField);
        missingExistingFallsBackToNew.TargetFieldName.Should().Be("missing_field");
        missingExistingFallsBackToNew.SuggestedFieldType.Should().Be(ContactFieldType.Boolean);
    }

    [Fact]
    public void AiPromptParser_BuildPrompt_IncludesCustomFieldsAndLimitsSamplesToFive()
    {
        var schema = new ContactSchema(
            Guid.NewGuid(),
            [new CustomFieldDefinition("plan_tier", "Plan Tier", ContactFieldType.String)]);

        var samples = Enumerable.Range(1, 7)
            .Select(i => (IReadOnlyDictionary<string, string>)new Dictionary<string, string>
            {
                ["Email"] = $"u{i}@example.com"
            })
            .ToList();

        var prompt = CsvColumnAiPromptParser.BuildPrompt(["Email", "MissingCol"], samples, schema);

        prompt.Should().Contain("plan_tier");
        prompt.Should().Contain("Plan Tier");
        prompt.Should().Contain("u5@example.com");
        prompt.Should().NotContain("u6@example.com");
    }

    [Fact]
    public void AiPromptParser_ParseMappings_HandlesBlankMalformedCodeFenceAndMissingHeaders()
    {
        CsvColumnAiPromptParser.ParseMappings(null, ["Email"], [], EmptyCustomFields).Should().BeEmpty();
        CsvColumnAiPromptParser.ParseMappings("   ", ["Email"], [], EmptyCustomFields).Should().BeEmpty();
        CsvColumnAiPromptParser.ParseMappings("{not valid json", ["Email"], [], EmptyCustomFields).Should().BeEmpty();

        const string fencedArray = """
            ```json
            [
              { "csvHeader": "", "targetKind": "Ignore" },
              { "csvHeader": "Work Email", "targetKind": "StandardField", "targetFieldName": "email" },
              { "csvHeader": "work email", "targetKind": "Ignore" }
            ]
            ```
            """;

        var parsed = CsvColumnAiPromptParser.ParseMappings(
            fencedArray,
            ["Work Email", "First Name"],
            [new Dictionary<string, string> { ["Work Email"] = "a@b.com", ["First Name"] = "Ada" }],
            EmptyCustomFields);

        parsed.Should().HaveCount(2);
        parsed[0].TargetKind.Should().Be(CsvTargetFieldKind.StandardField);
        parsed[0].TargetFieldName.Should().Be("email");
        parsed[0].Confidence.Should().Be(0.85);
        parsed[0].Reasoning.Should().Be("Mapped by Gemini AI");

        // Missing from AI JSON -> falls back to heuristic mapper
        parsed[1].TargetKind.Should().Be(CsvTargetFieldKind.StandardField);
        parsed[1].TargetFieldName.Should().Be("firstName");
    }

    [Fact]
    public async Task VectorStore_MatchByVectorAsync_HandlesGlobalKnowledgePromotionDowngradeAndFallbacks()
    {
        await using var vectorDb = CreateVectorDbContext();
        var tenantId = Guid.NewGuid();

        vectorDb.CsvColumnMappingVectors.AddRange(
            new CsvColumnMappingVector
            {
                Id = Guid.NewGuid(),
                TenantId = null,
                NormalizedHeader = DeterministicEmbeddingHelper.NormalizeHeaderText("Global Email"),
                RawHeaderExample = "Global Email",
                TargetKind = CsvTargetFieldKind.StandardField,
                TargetFieldName = "email",
                Embedding = new Vector(DeterministicEmbeddingHelper.GenerateDeterministicVector("Global Email")),
                IsUserConfirmed = false,
                UpdatedAt = DateTimeOffset.UtcNow
            },
            new CsvColumnMappingVector
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                NormalizedHeader = DeterministicEmbeddingHelper.NormalizeHeaderText("Removed Custom"),
                RawHeaderExample = "Removed Custom",
                TargetKind = CsvTargetFieldKind.ExistingCustomField,
                TargetFieldName = "deleted_field",
                SuggestedFieldType = ContactFieldType.String,
                Embedding = new Vector(DeterministicEmbeddingHelper.GenerateDeterministicVector("Removed Custom")),
                IsUserConfirmed = true,
                UpdatedAt = DateTimeOffset.UtcNow
            },
            new CsvColumnMappingVector
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                NormalizedHeader = DeterministicEmbeddingHelper.NormalizeHeaderText("Promoted Custom"),
                RawHeaderExample = "Promoted Custom",
                TargetKind = CsvTargetFieldKind.NewCustomField,
                TargetFieldName = "existing_now",
                SuggestedFieldType = ContactFieldType.String,
                Embedding = new Vector(DeterministicEmbeddingHelper.GenerateDeterministicVector("Promoted Custom")),
                IsUserConfirmed = false,
                UpdatedAt = DateTimeOffset.UtcNow
            });
        await vectorDb.SaveChangesAsync(TestContext.Current.CancellationToken);

        var failingGenerator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        failingGenerator
            .GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns<GeneratedEmbeddings<Embedding<float>>>(_ => throw new InvalidOperationException("Embeddings offline"));

        var store = new CsvColumnVectorStore(vectorDb, failingGenerator, NullLogger<CsvColumnVectorStore>.Instance);
        var existingFields = new Dictionary<string, CustomFieldDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            ["existing_now"] = new("existing_now", "Existing Now", ContactFieldType.Number)
        };

        var (matched, unmatched) = await store.MatchByVectorAsync(
            tenantId,
            ["Global Email", "Removed Custom", "Promoted Custom", "Totally Unknown Column ZZZ"],
            [],
            existingFields,
            TestContext.Current.CancellationToken);

        matched["Global Email"].Reasoning.Should().Contain("global knowledge");
        matched["Removed Custom"].TargetKind.Should().Be(CsvTargetFieldKind.NewCustomField);
        matched["Promoted Custom"].TargetKind.Should().Be(CsvTargetFieldKind.ExistingCustomField);
        matched["Promoted Custom"].SuggestedFieldType.Should().Be(ContactFieldType.Number);
        unmatched.Should().ContainSingle().Which.Should().Be("Totally Unknown Column ZZZ");
    }

    [Fact]
    public async Task VectorStore_UpsertLearnedMappingsAsync_RespectsUserConfirmedAndHandlesErrors()
    {
        await using var vectorDb = CreateVectorDbContext();
        var tenantId = Guid.NewGuid();
        var normalized = DeterministicEmbeddingHelper.NormalizeHeaderText("Confirmed Col");

        vectorDb.CsvColumnMappingVectors.Add(new CsvColumnMappingVector
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            NormalizedHeader = normalized,
            RawHeaderExample = "Confirmed Col",
            TargetKind = CsvTargetFieldKind.StandardField,
            TargetFieldName = "company",
            Embedding = new Vector(DeterministicEmbeddingHelper.GenerateDeterministicVector("Confirmed Col")),
            IsUserConfirmed = true,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await vectorDb.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Also exercise mismatched embedding count fallback
        var shortGenerator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        shortGenerator
            .GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new GeneratedEmbeddings<Embedding<float>>([])));

        var store = new CsvColumnVectorStore(vectorDb, shortGenerator, NullLogger<CsvColumnVectorStore>.Instance);

        await store.UpsertLearnedMappingsAsync(
            tenantId,
            [
                new CsvColumnMappingItem("Confirmed Col", "Acme", CsvTargetFieldKind.StandardField, "jobTitle", null, 0.9),
                new CsvColumnMappingItem("!!!", "x", CsvTargetFieldKind.NewCustomField, "ignored_blank_header", ContactFieldType.String, 0.9),
                new CsvColumnMappingItem("Blank Target", "x", CsvTargetFieldKind.Ignore, "  ", null, 0.9)
            ],
            isUserConfirmed: false,
            TestContext.Current.CancellationToken);

        var saved = await vectorDb.CsvColumnMappingVectors
            .SingleAsync(v => v.TenantId == tenantId, TestContext.Current.CancellationToken);
        saved.TargetFieldName.Should().Be("company");

        // Now dispose DbContext to cover exception-handling catch blocks in both methods
        await vectorDb.DisposeAsync();
        var disposedStore = new CsvColumnVectorStore(vectorDb, CreateDeterministicGenerator(), NullLogger<CsvColumnVectorStore>.Instance);

        var (matched, unmatched) = await disposedStore.MatchByVectorAsync(
            tenantId, ["Any Header"], [], EmptyCustomFields, TestContext.Current.CancellationToken);
        matched.Should().BeEmpty();
        unmatched.Should().ContainSingle();

        var act = () => disposedStore.UpsertLearnedMappingsAsync(
            tenantId,
            [new CsvColumnMappingItem("Any Header", "v", CsvTargetFieldKind.StandardField, "email", null, 0.95)],
            isUserConfirmed: true,
            TestContext.Current.CancellationToken);
        await act.Should().NotThrowAsync();
    }
}
