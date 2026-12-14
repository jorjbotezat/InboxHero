namespace InboxHero.SegmentationService.Infrastructure.AI;

public sealed class SegmentPromptMemoryService(
    SegmentationVectorDbContext vectorDbContext,
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    ILogger<SegmentPromptMemoryService> logger) : ISegmentPromptMemoryService
{
    private const int MaxPromptLength = 1000;
    private const double TenantMatchMinSimilarity = 0.45;
    private const double FallbackMatchMinSimilarity = 0.25;
    private const string ExampleCampaignIdPlaceholder = "<EXAMPLE_CAMPAIGN_ID>";
    private const string ExampleCampaignLinkPlaceholder = "<EXAMPLE_CAMPAIGN_ID>:<EXAMPLE_LINK_ID>";

    private static readonly JsonSerializerOptions CriteriaJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task<IReadOnlyList<SegmentPromptFewShotExample>> GetFewShotExamplesAsync(
        Guid tenantId,
        Vector queryVector,
        int maxExamples = 3,
        CancellationToken cancellationToken = default)
    {
        var limit = Math.Clamp(maxExamples, 1, 5);

        try
        {
            var candidates = await QueryCandidatesAsync(tenantId, queryVector, limit, cancellationToken);
            return BuildRankedExamples(tenantId, candidates, limit);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to query segment prompt vector memory for tenant {TenantId}.", tenantId);
            return [];
        }
    }

    public async Task LearnConfirmedPromptAsync(
        Guid tenantId,
        string promptText,
        Criteria finalCriteria,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || string.IsNullOrWhiteSpace(promptText) || finalCriteria is null)
        {
            return;
        }

        var trimmed = Truncate(promptText.Trim());
        var normalized = Truncate(DeterministicEmbeddingHelper.NormalizeHeaderText(trimmed));
        if (string.IsNullOrEmpty(normalized))
        {
            return;
        }

        try
        {
            var vector = await GenerateVectorSafeAsync(trimmed, cancellationToken);
            var criteriaJson = JsonSerializer.Serialize(finalCriteria, CriteriaJsonOptions);
            await UpsertPromptVectorAsync(tenantId, normalized, trimmed, criteriaJson, vector, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to persist learned segment prompt vector for tenant {TenantId}.", tenantId);
        }
    }

    private Task<List<(SegmentPromptVector Entity, double Similarity)>> QueryCandidatesAsync(
        Guid tenantId,
        Vector queryVector,
        int limit,
        CancellationToken cancellationToken) =>
        vectorDbContext.Database.IsNpgsql()
            ? QueryNpgsqlCandidatesAsync(tenantId, queryVector, Math.Max(limit * 4, 20), cancellationToken)
            : QueryInMemoryCandidatesAsync(tenantId, queryVector, cancellationToken);

    private async Task<List<(SegmentPromptVector Entity, double Similarity)>> QueryNpgsqlCandidatesAsync(
        Guid tenantId,
        Vector queryVector,
        int takeCount,
        CancellationToken cancellationToken)
    {
        var dbRows = await vectorDbContext.SegmentPromptVectors
            .AsNoTracking()
            .Where(v => ((tenantId != Guid.Empty && v.TenantId == tenantId) || v.TenantId == null) && v.IsUserConfirmed)
            .Select(v => new { Entity = v, Distance = v.Embedding.CosineDistance(queryVector) })
            .OrderBy(x => x.Distance)
            .Take(takeCount)
            .ToListAsync(cancellationToken);

        return [.. dbRows.Select(x => (x.Entity, Similarity: 1.0 - x.Distance))];
    }

    private async Task<List<(SegmentPromptVector Entity, double Similarity)>> QueryInMemoryCandidatesAsync(
        Guid tenantId,
        Vector queryVector,
        CancellationToken cancellationToken)
    {
        var rows = await vectorDbContext.SegmentPromptVectors
            .AsNoTracking()
            .Where(v => ((tenantId != Guid.Empty && v.TenantId == tenantId) || v.TenantId == null) && v.IsUserConfirmed)
            .ToListAsync(cancellationToken);

        var queryArr = queryVector.ToArray();
        return [.. rows.Select(v => (
            Entity: v,
            Similarity: DeterministicEmbeddingHelper.ComputeCosineSimilarity(queryArr, v.Embedding.ToArray())))];
    }

    private static List<SegmentPromptFewShotExample> BuildRankedExamples(
        Guid tenantId,
        List<(SegmentPromptVector Entity, double Similarity)> candidates,
        int limit)
    {
        var ranked = candidates
            .Where(c => c.Similarity >= FallbackMatchMinSimilarity)
            .OrderByDescending(c => tenantId != Guid.Empty && c.Entity.TenantId == tenantId && c.Similarity >= TenantMatchMinSimilarity)
            .ThenByDescending(c => c.Similarity);

        var results = new List<SegmentPromptFewShotExample>(limit);
        foreach (var (entity, similarity) in ranked)
        {
            var sanitizedJson = SanitizeCriteriaJson(entity.CriteriaJson);
            if (sanitizedJson is null)
            {
                continue;
            }

            results.Add(new SegmentPromptFewShotExample(
                entity.PromptText,
                sanitizedJson,
                Math.Round(Math.Clamp(similarity, 0.0, 1.0), 4),
                entity.TenantId.HasValue));

            if (results.Count >= limit)
            {
                break;
            }
        }

        return results;
    }

    private static string? SanitizeCriteriaJson(string criteriaJson)
    {
        try
        {
            var parsed = JsonSerializer.Deserialize<Criteria>(criteriaJson, CriteriaJsonOptions);
            return parsed is null ? null : JsonSerializer.Serialize(SanitizeCriteria(parsed), CriteriaJsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Criteria SanitizeCriteria(Criteria criteria)
    {
        if (criteria.SubCriteria is { Count: > 0 })
        {
            return new Criteria(
                criteria.Field,
                criteria.Value,
                criteria.Operation,
                criteria.SegmentOperation,
                [.. criteria.SubCriteria.Select(SanitizeCriteria)]);
        }

        var sanitizedValue = criteria.Operation switch
        {
            { } op when CampaignEngagementValueParser.IsSpecificLinkOperation(op) => ExampleCampaignLinkPlaceholder,
            { } op when CampaignEngagementValueParser.IsEngagementOperation(op) => ExampleCampaignIdPlaceholder,
            _ => criteria.Value
        };

        return new Criteria(criteria.Field, sanitizedValue, criteria.Operation, criteria.SegmentOperation, criteria.SubCriteria);
    }

    private async Task<Vector> GenerateVectorSafeAsync(string promptText, CancellationToken cancellationToken)
    {
        try
        {
            var generated = await embeddingGenerator.GenerateAsync([promptText], cancellationToken: cancellationToken);
            if (generated.Count > 0)
            {
                return new Vector(generated[0].Vector.ToArray());
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Embedding generator failed while learning segment prompt; using deterministic vector.");
        }

        return new Vector(DeterministicEmbeddingHelper.GenerateDeterministicVector(promptText));
    }

    private async Task UpsertPromptVectorAsync(
        Guid tenantId,
        string normalized,
        string promptText,
        string criteriaJson,
        Vector vector,
        CancellationToken cancellationToken)
    {
        var existing = await vectorDbContext.SegmentPromptVectors
            .AsTracking()
            .FirstOrDefaultAsync(v => v.TenantId == tenantId && v.NormalizedPrompt == normalized, cancellationToken);

        if (existing is not null)
        {
            existing.PromptText = promptText;
            existing.CriteriaJson = criteriaJson;
            existing.Embedding = vector;
            existing.IsUserConfirmed = true;
            existing.UpdatedAt = DateTimeOffset.UtcNow;
        }
        else
        {
            await vectorDbContext.SegmentPromptVectors.AddAsync(new SegmentPromptVector
            {
                TenantId = tenantId,
                NormalizedPrompt = normalized,
                PromptText = promptText,
                CriteriaJson = criteriaJson,
                Embedding = vector,
                IsUserConfirmed = true,
                UpdatedAt = DateTimeOffset.UtcNow
            }, cancellationToken);
        }

        await vectorDbContext.SaveChangesAsync(cancellationToken);
    }

    private static string Truncate(string value) =>
        value.Length <= MaxPromptLength ? value : value[..MaxPromptLength];
}
