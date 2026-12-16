namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public sealed class CsvColumnAiMapper(
    CsvColumnVectorDbContext vectorDbContext,
    IChatClient chatClient,
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    ILogger<CsvColumnAiMapper> logger) : ICsvColumnAiMapper
{
    public const double VectorSimilarityThreshold = 0.85;
    public const double AutoLearnConfidenceThreshold = 0.75;

    private readonly CsvColumnVectorStore _vectorStore = new(vectorDbContext, embeddingGenerator, logger);

    public async Task<IReadOnlyList<CsvColumnMappingItem>> ProposeMappingsAsync(
        Guid tenantId,
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows,
        ContactSchema? schema,
        CancellationToken cancellationToken = default)
    {
        if (headers.Count == 0)
        {
            return [];
        }

        var existingCustomFields = schema?.Fields.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase)
            ?? [with(StringComparer.OrdinalIgnoreCase)];

        var (matchedByHeader, unmatchedHeaders) = await _vectorStore.MatchByVectorAsync(
            tenantId, headers, sampleRows, existingCustomFields, cancellationToken);

        if (unmatchedHeaders.Count > 0)
        {
            await ResolveAndLearnUnmatchedAsync(
                tenantId, unmatchedHeaders, sampleRows, schema, existingCustomFields, matchedByHeader, cancellationToken);
        }

        return BuildOrderedMappings(headers, sampleRows, matchedByHeader);
    }

    public async Task LearnUserMappingsAsync(
        Guid tenantId,
        IReadOnlyList<CsvColumnMappingItem> confirmedMappings,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || confirmedMappings.Count == 0)
        {
            return;
        }

        var learnable = confirmedMappings
            .Where(m => m.TargetKind != CsvTargetFieldKind.Ignore && !string.IsNullOrWhiteSpace(m.TargetFieldName))
            .ToList();

        if (learnable.Count == 0)
        {
            return;
        }

        await _vectorStore.UpsertLearnedMappingsAsync(tenantId, learnable, isUserConfirmed: true, cancellationToken);
    }

    public static ContactFieldType InferFieldTypeFromSamples(
        string header,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows) =>
        CsvColumnHeuristicMapper.InferFieldTypeFromSamples(header, sampleRows);

    public static string ToSafeCustomFieldKey(string rawHeader) =>
        CsvColumnHeuristicMapper.ToSafeCustomFieldKey(rawHeader);

    private async Task ResolveAndLearnUnmatchedAsync(
        Guid tenantId,
        IReadOnlyList<string> unmatchedHeaders,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows,
        ContactSchema? schema,
        IReadOnlyDictionary<string, CustomFieldDefinition> existingCustomFields,
        Dictionary<string, CsvColumnMappingItem> matchedByHeader,
        CancellationToken cancellationToken)
    {
        var aiMappings = await ResolveWithAiOrFallbackAsync(
            unmatchedHeaders, sampleRows, schema, existingCustomFields, cancellationToken);

        var vectorsToAutoLearn = new List<CsvColumnMappingItem>();
        foreach (var mapping in aiMappings)
        {
            matchedByHeader[mapping.CsvHeader] = mapping;
            if (IsAutoLearnable(mapping))
            {
                vectorsToAutoLearn.Add(mapping);
            }
        }

        if (vectorsToAutoLearn.Count > 0)
        {
            await _vectorStore.UpsertLearnedMappingsAsync(tenantId, vectorsToAutoLearn, isUserConfirmed: false, cancellationToken);
        }
    }

    private async Task<List<CsvColumnMappingItem>> ResolveWithAiOrFallbackAsync(
        IReadOnlyList<string> unmatchedHeaders,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows,
        ContactSchema? schema,
        IReadOnlyDictionary<string, CustomFieldDefinition> existingCustomFields,
        CancellationToken cancellationToken)
    {
        try
        {
            var prompt = CsvColumnAiPromptParser.BuildPrompt(unmatchedHeaders, sampleRows, schema);
            List<ChatMessage> messages =
            [
                new(ChatRole.System, CsvColumnAiPromptParser.SystemPrompt),
                new(ChatRole.User, prompt)
            ];

            var response = await chatClient.GetResponseAsync(
                messages,
                new ChatOptions { Temperature = 0.1f },
                cancellationToken);

            var parsed = CsvColumnAiPromptParser.ParseMappings(response.Text, unmatchedHeaders, sampleRows, existingCustomFields);
            if (parsed.Count > 0)
            {
                return parsed;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "AI column mapping via IChatClient failed or was unconfigured; using deterministic fallback.");
        }

        return [.. unmatchedHeaders.Select(h => CsvColumnHeuristicMapper.HeuristicMap(h, sampleRows, existingCustomFields))];
    }

    private static bool IsAutoLearnable(CsvColumnMappingItem mapping) =>
        mapping.Confidence >= AutoLearnConfidenceThreshold
        && mapping.TargetKind != CsvTargetFieldKind.Ignore
        && !string.IsNullOrWhiteSpace(mapping.TargetFieldName);

    private static List<CsvColumnMappingItem> BuildOrderedMappings(
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows,
        Dictionary<string, CsvColumnMappingItem> matchedByHeader) =>
        [.. headers
            .Select(h => matchedByHeader.TryGetValue(h, out var item)
                ? item
                : new CsvColumnMappingItem(
                    h,
                    CsvColumnHeuristicMapper.GetFirstSampleValue(h, sampleRows),
                    CsvTargetFieldKind.Ignore,
                    null,
                    null,
                    0.0,
                    "Unmapped column"))];
}
