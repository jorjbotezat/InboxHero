namespace InboxHero.ContactManagementApi.Infrastructure.Import;

internal sealed class CsvColumnVectorStore(
    CsvColumnVectorDbContext vectorDbContext,
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    ILogger logger)
{
    internal async Task<(Dictionary<string, CsvColumnMappingItem> Matched, List<string> Unmatched)> MatchByVectorAsync(
        Guid tenantId,
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows,
        IReadOnlyDictionary<string, CustomFieldDefinition> existingCustomFields,
        CancellationToken cancellationToken)
    {
        var headerVectors = await GenerateVectorsSafeAsync(headers, cancellationToken);
        var matchedByHeader = new Dictionary<string, CsvColumnMappingItem>(StringComparer.Ordinal);
        var unmatchedHeaders = new List<string>();

        for (var i = 0; i < headers.Count; i++)
        {
            var header = headers[i];
            var match = await FindBestVectorMatchAsync(tenantId, headerVectors[i], existingCustomFields, cancellationToken);
            if (match is not null)
            {
                matchedByHeader[header] = match with
                {
                    CsvHeader = header,
                    SampleValue = CsvColumnHeuristicMapper.GetFirstSampleValue(header, sampleRows)
                };
            }
            else
            {
                unmatchedHeaders.Add(header);
            }
        }

        return (matchedByHeader, unmatchedHeaders);
    }

    internal async Task UpsertLearnedMappingsAsync(
        Guid tenantId,
        List<CsvColumnMappingItem> mappings,
        bool isUserConfirmed,
        CancellationToken cancellationToken)
    {
        try
        {
            var headers = mappings.Select(m => m.CsvHeader).ToList();
            var vectors = await GenerateVectorsSafeAsync(headers, cancellationToken);
            var existingByNormalized = await LoadExistingVectorsAsync(tenantId, headers, cancellationToken);

            for (var i = 0; i < mappings.Count; i++)
            {
                await ApplyVectorUpsertAsync(tenantId, mappings[i], vectors[i], isUserConfirmed, existingByNormalized, cancellationToken);
            }

            await vectorDbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to persist learned CSV column mappings for tenant {TenantId}.", tenantId);
        }
    }

    private async Task<CsvColumnMappingItem?> FindBestVectorMatchAsync(
        Guid tenantId,
        Vector queryVector,
        IReadOnlyDictionary<string, CustomFieldDefinition> existingCustomFields,
        CancellationToken cancellationToken)
    {
        try
        {
            var candidates = vectorDbContext.Database.IsNpgsql()
                ? await QueryNpgsqlCandidatesAsync(tenantId, queryVector, cancellationToken)
                : await QueryInMemoryCandidatesAsync(tenantId, queryVector, cancellationToken);

            var best = SelectBestCandidate(tenantId, candidates);
            return best.Entity is null ? null : BuildVectorMappingItem(best.Entity, best.Similarity, existingCustomFields);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "pgvector similarity lookup failed; falling through to AI/heuristic mapping.");
            return null;
        }
    }

    private async Task<List<(CsvColumnMappingVector Entity, double Similarity)>> QueryNpgsqlCandidatesAsync(
        Guid tenantId,
        Vector queryVector,
        CancellationToken cancellationToken)
    {
        var dbRows = await vectorDbContext.CsvColumnMappingVectors
            .AsNoTracking()
            .Where(v => v.TenantId == tenantId || v.TenantId == null)
            .Select(v => new { Entity = v, Distance = v.Embedding.CosineDistance(queryVector) })
            .OrderBy(x => x.Distance)
            .Take(5)
            .ToListAsync(cancellationToken);

        return [.. dbRows.Select(x => (x.Entity, Similarity: 1.0 - x.Distance))];
    }

    private async Task<List<(CsvColumnMappingVector Entity, double Similarity)>> QueryInMemoryCandidatesAsync(
        Guid tenantId,
        Vector queryVector,
        CancellationToken cancellationToken)
    {
        var allRows = await vectorDbContext.CsvColumnMappingVectors
            .AsNoTracking()
            .Where(v => v.TenantId == tenantId || v.TenantId == null)
            .ToListAsync(cancellationToken);

        var queryArr = queryVector.ToArray();
        return [.. allRows
            .Select(v => (Entity: v, Similarity: DeterministicEmbeddingHelper.ComputeCosineSimilarity(queryArr, v.Embedding.ToArray())))
            .OrderByDescending(x => x.Similarity)
            .Take(5)];
    }

    private static (CsvColumnMappingVector Entity, double Similarity) SelectBestCandidate(
        Guid tenantId,
        List<(CsvColumnMappingVector Entity, double Similarity)> candidates)
    {
        var bestTenant = candidates
            .Where(c => c.Entity.TenantId == tenantId && c.Similarity >= CsvColumnAiMapper.VectorSimilarityThreshold)
            .OrderByDescending(c => c.Entity.IsUserConfirmed)
            .ThenByDescending(c => c.Similarity)
            .FirstOrDefault();

        if (bestTenant.Entity is not null)
        {
            return bestTenant;
        }

        return candidates
            .Where(c => c.Similarity >= CsvColumnAiMapper.VectorSimilarityThreshold)
            .OrderByDescending(c => c.Similarity)
            .FirstOrDefault();
    }

    private static CsvColumnMappingItem BuildVectorMappingItem(
        CsvColumnMappingVector entity,
        double similarity,
        IReadOnlyDictionary<string, CustomFieldDefinition> existingCustomFields)
    {
        var (targetKind, targetFieldName, fieldType) = ResolveVectorTargetField(entity, existingCustomFields);
        var sourceTag = entity.TenantId.HasValue ? "tenant memory" : "global knowledge";

        return new CsvColumnMappingItem(
            entity.RawHeaderExample,
            null,
            targetKind,
            targetFieldName,
            fieldType,
            Math.Round(Math.Clamp(similarity, 0.0, 1.0), 4),
            $"Matched via pgvector {sourceTag} ('{entity.NormalizedHeader}')");
    }

    private static (CsvTargetFieldKind Kind, string FieldName, ContactFieldType? FieldType) ResolveVectorTargetField(
        CsvColumnMappingVector entity,
        IReadOnlyDictionary<string, CustomFieldDefinition> existingCustomFields)
    {
        var targetKind = entity.TargetKind;
        var targetFieldName = entity.TargetFieldName;
        var fieldType = entity.SuggestedFieldType;

        if (targetKind == CsvTargetFieldKind.ExistingCustomField)
        {
            return existingCustomFields.TryGetValue(targetFieldName, out var existingDef)
                ? (CsvTargetFieldKind.ExistingCustomField, existingDef.Name, existingDef.Type)
                : (CsvTargetFieldKind.NewCustomField, targetFieldName, fieldType);
        }

        if (targetKind == CsvTargetFieldKind.NewCustomField &&
            existingCustomFields.TryGetValue(targetFieldName, out var promotedDef))
        {
            return (CsvTargetFieldKind.ExistingCustomField, promotedDef.Name, promotedDef.Type);
        }

        return (targetKind, targetFieldName, fieldType);
    }

    private async Task<Dictionary<string, CsvColumnMappingVector>> LoadExistingVectorsAsync(
        Guid tenantId,
        IReadOnlyList<string> headers,
        CancellationToken cancellationToken)
    {
        var normalizedKeys = headers
            .Select(DeterministicEmbeddingHelper.NormalizeHeaderText)
            .Where(n => !string.IsNullOrEmpty(n))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var existingRows = await vectorDbContext.CsvColumnMappingVectors
            .Where(v => v.TenantId == tenantId && normalizedKeys.Contains(v.NormalizedHeader))
            .ToListAsync(cancellationToken);

        return existingRows
            .GroupBy(v => v.NormalizedHeader, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
    }

    private async Task ApplyVectorUpsertAsync(
        Guid tenantId,
        CsvColumnMappingItem mapping,
        Vector vector,
        bool isUserConfirmed,
        Dictionary<string, CsvColumnMappingVector> existingByNormalized,
        CancellationToken cancellationToken)
    {
        var normalized = DeterministicEmbeddingHelper.NormalizeHeaderText(mapping.CsvHeader);
        if (string.IsNullOrEmpty(normalized) || string.IsNullOrWhiteSpace(mapping.TargetFieldName))
        {
            return;
        }

        if (existingByNormalized.TryGetValue(normalized, out var existing))
        {
            UpdateExistingVector(existing, mapping, vector, isUserConfirmed);
            return;
        }

        var created = CreateVectorEntity(tenantId, normalized, mapping, vector, isUserConfirmed);
        existingByNormalized[normalized] = created;
        await vectorDbContext.CsvColumnMappingVectors.AddAsync(created, cancellationToken);
    }

    private static void UpdateExistingVector(
        CsvColumnMappingVector existing,
        CsvColumnMappingItem mapping,
        Vector vector,
        bool isUserConfirmed)
    {
        if (existing.IsUserConfirmed && !isUserConfirmed)
        {
            return;
        }

        existing.RawHeaderExample = mapping.CsvHeader.Trim();
        existing.TargetKind = mapping.TargetKind;
        existing.TargetFieldName = mapping.TargetFieldName!.Trim();
        existing.SuggestedFieldType = mapping.SuggestedFieldType;
        existing.Embedding = vector;
        existing.IsUserConfirmed = existing.IsUserConfirmed || isUserConfirmed;
        existing.UpdatedAt = DateTimeOffset.UtcNow;
    }

    private static CsvColumnMappingVector CreateVectorEntity(
        Guid tenantId,
        string normalized,
        CsvColumnMappingItem mapping,
        Vector vector,
        bool isUserConfirmed) =>
        new()
        {
            TenantId = tenantId,
            NormalizedHeader = normalized,
            RawHeaderExample = mapping.CsvHeader.Trim(),
            TargetKind = mapping.TargetKind,
            TargetFieldName = mapping.TargetFieldName!.Trim(),
            SuggestedFieldType = mapping.SuggestedFieldType,
            Embedding = vector,
            IsUserConfirmed = isUserConfirmed,
            UpdatedAt = DateTimeOffset.UtcNow
        };

    private async Task<List<Vector>> GenerateVectorsSafeAsync(
        IReadOnlyList<string> headers,
        CancellationToken cancellationToken)
    {
        try
        {
            var generated = await embeddingGenerator.GenerateAsync(headers, cancellationToken: cancellationToken);
            if (generated.Count == headers.Count)
            {
                return [.. generated.Select(e => new Vector(e.Vector.ToArray()))];
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Embedding generator failed; falling back to local deterministic embeddings.");
        }

        return [.. headers.Select(h => new Vector(DeterministicEmbeddingHelper.GenerateDeterministicVector(h)))];
    }
}
