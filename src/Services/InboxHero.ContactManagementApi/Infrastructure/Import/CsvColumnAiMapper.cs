using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using InboxHero.ContactManagementApi.Features.Contacts.Import.Analyze;
using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;
using InboxHero.Shared.AI;
using Microsoft.Extensions.AI;
using Pgvector;
using Pgvector.EntityFrameworkCore;

namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public sealed class CsvColumnAiMapper(
    CsvColumnVectorDbContext vectorDbContext,
    IChatClient chatClient,
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    ILogger<CsvColumnAiMapper> logger) : ICsvColumnAiMapper
{
    public const double VectorSimilarityThreshold = 0.85;
    public const double AutoLearnConfidenceThreshold = 0.75;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly HashSet<string> StandardFieldNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "email", "firstName", "lastName", "phoneNumber", "company", "jobTitle"
    };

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

        var (matchedByHeader, unmatchedHeaders) = await MatchByVectorAsync(
            tenantId, headers, sampleRows, existingCustomFields, cancellationToken);

        if (unmatchedHeaders.Count > 0)
        {
            await ResolveAndLearnUnmatchedAsync(
                tenantId, unmatchedHeaders, sampleRows, schema, existingCustomFields, matchedByHeader, cancellationToken);
        }

        return BuildOrderedMappings(headers, sampleRows, matchedByHeader);
    }

    private async Task<(Dictionary<string, CsvColumnMappingItem> Matched, List<string> Unmatched)> MatchByVectorAsync(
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
                matchedByHeader[header] = match with { CsvHeader = header, SampleValue = GetFirstSampleValue(header, sampleRows) };
            }
            else
            {
                unmatchedHeaders.Add(header);
            }
        }

        return (matchedByHeader, unmatchedHeaders);
    }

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
            await UpsertLearnedMappingsAsync(tenantId, vectorsToAutoLearn, isUserConfirmed: false, cancellationToken);
        }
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
                    h, GetFirstSampleValue(h, sampleRows), CsvTargetFieldKind.Ignore, null, null, 0.0, "Unmapped column"))];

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

        await UpsertLearnedMappingsAsync(tenantId, learnable, isUserConfirmed: true, cancellationToken);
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
            .Select(v => (Entity: v, Similarity: ComputeCosineSimilarity(queryArr, v.Embedding.ToArray())))
            .OrderByDescending(x => x.Similarity)
            .Take(5)];
    }

    private static (CsvColumnMappingVector Entity, double Similarity) SelectBestCandidate(
        Guid tenantId,
        List<(CsvColumnMappingVector Entity, double Similarity)> candidates)
    {
        var bestTenant = candidates
            .Where(c => c.Entity.TenantId == tenantId && c.Similarity >= VectorSimilarityThreshold)
            .OrderByDescending(c => c.Entity.IsUserConfirmed)
            .ThenByDescending(c => c.Similarity)
            .FirstOrDefault();

        if (bestTenant.Entity is not null)
        {
            return bestTenant;
        }

        return candidates
            .Where(c => c.Similarity >= VectorSimilarityThreshold)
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

    private async Task<List<CsvColumnMappingItem>> ResolveWithAiOrFallbackAsync(
        IReadOnlyList<string> unmatchedHeaders,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows,
        ContactSchema? schema,
        IReadOnlyDictionary<string, CustomFieldDefinition> existingCustomFields,
        CancellationToken cancellationToken)
    {
        try
        {
            var prompt = BuildAiPrompt(unmatchedHeaders, sampleRows, schema);
            var messages = new List<ChatMessage>
            {
                new(ChatRole.System,
                    "You are a precise data-mapping assistant for a CRM contact importer. " +
                    "Return ONLY a JSON array of objects, one for each CSV header, with keys: " +
                    "csvHeader, targetKind (StandardField | ExistingCustomField | NewCustomField | Ignore), " +
                    "targetFieldName, suggestedFieldType (String | Number | Date | Boolean | null), confidence (0.0 to 1.0), reasoning."),
                new(ChatRole.User, prompt)
            };

            var response = await chatClient.GetResponseAsync(
                messages,
                new ChatOptions { Temperature = 0.1f },
                cancellationToken);

            var parsed = ParseAiMappings(response.Text, unmatchedHeaders, sampleRows, existingCustomFields);
            if (parsed.Count > 0)
            {
                return parsed;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "AI column mapping via IChatClient failed or was unconfigured; using deterministic fallback.");
        }

        return [.. unmatchedHeaders.Select(h => HeuristicMap(h, sampleRows, existingCustomFields))];
    }

    private static string BuildAiPrompt(
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows,
        ContactSchema? schema)
    {
        var sb = new StringBuilder();
        AppendStandardFieldsSection(sb);
        AppendCustomFieldsSection(sb, schema);
        AppendSampleColumnsSection(sb, headers, sampleRows);
        return sb.ToString();
    }

    private static void AppendStandardFieldsSection(StringBuilder sb)
    {
        sb.AppendLine("Map each CSV column to the best target contact field.");
        sb.AppendLine("Standard Contact Fields (use TargetKind='StandardField' and exact camelCase name):");
        sb.AppendLine("- email (required contact email)");
        sb.AppendLine("- firstName");
        sb.AppendLine("- lastName");
        sb.AppendLine("- phoneNumber");
        sb.AppendLine("- company");
        sb.AppendLine("- jobTitle");
        sb.AppendLine();
    }

    private static void AppendCustomFieldsSection(StringBuilder sb, ContactSchema? schema)
    {
        sb.AppendLine("Existing Tenant Custom Fields (use TargetKind='ExistingCustomField' and exact snake_case name):");
        if (schema is null || schema.Fields.Count == 0)
        {
            sb.AppendLine("- (none defined)");
        }
        else
        {
            foreach (var f in schema.Fields)
            {
                sb.AppendLine($"- {f.Name} (DisplayName: \"{f.DisplayName}\", Type: {f.Type})");
            }
        }

        sb.AppendLine();
        sb.AppendLine("For useful columns that do not match a standard or existing custom field, use TargetKind='NewCustomField', " +
                      "a valid snake_case targetFieldName matching ^[a-z][a-z0-9_]{0,63}$ (not a reserved standard field name), " +
                      "and infer suggestedFieldType from samples (String, Number, Date, Boolean).");
        sb.AppendLine("For irrelevant columns (like internal row numbers/empty IDs), use TargetKind='Ignore' and targetFieldName=null.");
        sb.AppendLine();
    }

    private static void AppendSampleColumnsSection(
        StringBuilder sb,
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows)
    {
        sb.AppendLine("CSV Columns and up to 5 sample values:");
        foreach (var header in headers)
        {
            var samples = sampleRows
                .Select(r => r.TryGetValue(header, out var v) ? v : string.Empty)
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Take(5)
                .ToList();

            sb.AppendLine($"- Header: {JsonSerializer.Serialize(header)} | Samples: {JsonSerializer.Serialize(samples)}");
        }
    }

    private static List<CsvColumnMappingItem> ParseAiMappings(
        string? rawText,
        IReadOnlyList<string> expectedHeaders,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows,
        IReadOnlyDictionary<string, CustomFieldDefinition> existingCustomFields)
    {
        var records = DeserializeAiRecords(rawText);
        if (records.Count == 0)
        {
            return [];
        }

        var byHeader = records
            .Where(r => !string.IsNullOrWhiteSpace(r.CsvHeader))
            .GroupBy(r => r.CsvHeader!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        return [.. expectedHeaders.Select(h => MapParsedHeader(h, byHeader, sampleRows, existingCustomFields))];
    }

    private static List<AiMappingRecord> DeserializeAiRecords(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return [];
        }

        var cleaned = StripMarkdownCodeFence(rawText);
        try
        {
            if (cleaned.TrimStart().StartsWith('['))
            {
                return JsonSerializer.Deserialize<List<AiMappingRecord>>(cleaned, JsonOptions) ?? [];
            }

            return JsonSerializer.Deserialize<AiMappingEnvelope>(cleaned, JsonOptions)?.Mappings ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static CsvColumnMappingItem MapParsedHeader(
        string header,
        IReadOnlyDictionary<string, AiMappingRecord> byHeader,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows,
        IReadOnlyDictionary<string, CustomFieldDefinition> existingCustomFields)
    {
        if (!byHeader.TryGetValue(header, out var rec))
        {
            return HeuristicMap(header, sampleRows, existingCustomFields);
        }

        return NormalizeMappingDecision(
            header,
            GetFirstSampleValue(header, sampleRows),
            rec.TargetKind,
            rec.TargetFieldName,
            rec.SuggestedFieldType,
            rec.Confidence ?? 0.85,
            rec.Reasoning ?? "Mapped by Gemini AI",
            sampleRows,
            existingCustomFields);
    }

    private static CsvColumnMappingItem NormalizeMappingDecision(
        string header,
        string? sampleValue,
        CsvTargetFieldKind targetKind,
        string? targetFieldName,
        ContactFieldType? suggestedType,
        double confidence,
        string? reasoning,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows,
        IReadOnlyDictionary<string, CustomFieldDefinition> existingCustomFields)
    {
        confidence = Math.Clamp(confidence, 0.0, 1.0);
        if (targetKind == CsvTargetFieldKind.Ignore || string.IsNullOrWhiteSpace(targetFieldName))
        {
            return new CsvColumnMappingItem(header, sampleValue, CsvTargetFieldKind.Ignore, null, null, confidence, reasoning);
        }

        if (targetKind == CsvTargetFieldKind.StandardField)
        {
            var matchedStd = StandardFieldNames.FirstOrDefault(s => string.Equals(s, targetFieldName.Trim(), StringComparison.OrdinalIgnoreCase));
            if (matchedStd is not null)
            {
                return new CsvColumnMappingItem(header, sampleValue, CsvTargetFieldKind.StandardField, matchedStd, null, confidence, reasoning);
            }
        }

        return NormalizeCustomFieldDecision(
            header, sampleValue, targetKind, targetFieldName, suggestedType, confidence, reasoning, sampleRows, existingCustomFields);
    }

    private static CsvColumnMappingItem NormalizeCustomFieldDecision(
        string header,
        string? sampleValue,
        CsvTargetFieldKind targetKind,
        string targetFieldName,
        ContactFieldType? suggestedType,
        double confidence,
        string? reasoning,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows,
        IReadOnlyDictionary<string, CustomFieldDefinition> existingCustomFields)
    {
        var lookupKey = targetKind == CsvTargetFieldKind.ExistingCustomField
            ? targetFieldName.Trim()
            : ToSafeCustomFieldKey(targetFieldName);

        if (existingCustomFields.TryGetValue(lookupKey, out var existingDef) ||
            existingCustomFields.TryGetValue(ToSafeCustomFieldKey(targetFieldName), out existingDef))
        {
            return new CsvColumnMappingItem(
                header, sampleValue, CsvTargetFieldKind.ExistingCustomField, existingDef.Name, existingDef.Type, confidence, reasoning);
        }

        var slug = ToSafeCustomFieldKey(targetFieldName);
        var inferredType = suggestedType ?? InferFieldTypeFromSamples(header, sampleRows);
        return new CsvColumnMappingItem(
            header, sampleValue, CsvTargetFieldKind.NewCustomField, slug, inferredType, confidence, reasoning);
    }

    private static CsvColumnMappingItem HeuristicMap(
        string header,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows,
        IReadOnlyDictionary<string, CustomFieldDefinition> existingCustomFields)
    {
        var sampleValue = GetFirstSampleValue(header, sampleRows);
        var normalized = DeterministicEmbeddingHelper.NormalizeHeaderText(header);

        var stdField = MatchStandardFieldHeader(normalized);
        if (stdField is not null)
        {
            return new CsvColumnMappingItem(
                header, sampleValue, CsvTargetFieldKind.StandardField, stdField, null, 0.92, "Matched standard field pattern");
        }

        var slug = ToSafeCustomFieldKey(header);
        var existingMatch = MatchExistingCustomField(header, sampleValue, slug, normalized, existingCustomFields);
        if (existingMatch is not null)
        {
            return existingMatch;
        }

        var inferredType = InferFieldTypeFromSamples(header, sampleRows);
        return new CsvColumnMappingItem(
            header, sampleValue, CsvTargetFieldKind.NewCustomField, slug, inferredType, 0.70, $"Proposed new custom field ({inferredType})");
    }

    private static string? MatchStandardFieldHeader(string normalized) => normalized switch
    {
        "email" or "e mail" or "email address" or "e mail address" or "mail" or "contact email" or "primary email" or "work email" => "email",
        "first name" or "firstname" or "fname" or "given name" or "forename" => "firstName",
        "last name" or "lastname" or "lname" or "surname" or "family name" => "lastName",
        "phone" or "phone number" or "phonenumber" or "mobile" or "cell" or "telephone" or "tel" => "phoneNumber",
        "company" or "company name" or "organization" or "org" or "employer" or "account" => "company",
        "job title" or "jobtitle" or "title" or "role" or "position" or "occupation" => "jobTitle",
        _ => null
    };

    private static CsvColumnMappingItem? MatchExistingCustomField(
        string header,
        string? sampleValue,
        string slug,
        string normalized,
        IReadOnlyDictionary<string, CustomFieldDefinition> existingCustomFields)
    {
        if (existingCustomFields.TryGetValue(slug, out var existingDef))
        {
            return new CsvColumnMappingItem(
                header, sampleValue, CsvTargetFieldKind.ExistingCustomField, existingDef.Name, existingDef.Type, 0.90, $"Matched existing custom field '{existingDef.DisplayName}'");
        }

        var byDisplayName = existingCustomFields.Values.FirstOrDefault(def =>
            string.Equals(DeterministicEmbeddingHelper.NormalizeHeaderText(def.DisplayName), normalized, StringComparison.OrdinalIgnoreCase));

        return byDisplayName is null
            ? null
            : new CsvColumnMappingItem(
                header, sampleValue, CsvTargetFieldKind.ExistingCustomField, byDisplayName.Name, byDisplayName.Type, 0.88, $"Matched existing custom field '{byDisplayName.DisplayName}'");
    }

    public static ContactFieldType InferFieldTypeFromSamples(
        string header,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows)
    {
        var values = sampleRows
            .Select(r => r.TryGetValue(header, out var v) ? v?.Trim() : null)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Cast<string>()
            .ToList();

        if (values.Count == 0)
        {
            return ContactFieldType.String;
        }

        if (values.All(v => bool.TryParse(v, out _)))
        {
            return ContactFieldType.Boolean;
        }

        if (values.All(v => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)
                            && !double.IsNaN(d) && !double.IsInfinity(d)))
        {
            return ContactFieldType.Number;
        }

        if (values.All(v => DateTimeOffset.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _)))
        {
            return ContactFieldType.Date;
        }

        return ContactFieldType.String;
    }

    public static string ToSafeCustomFieldKey(string rawHeader)
    {
        var candidate = SanitizeToSnakeCase(rawHeader);
        if (string.IsNullOrEmpty(candidate) || !char.IsAsciiLetterLower(candidate[0]))
        {
            candidate = $"field_{candidate}".TrimEnd('_');
        }

        if (candidate.Length > 64)
        {
            candidate = candidate[..64].TrimEnd('_');
        }

        if (ContactFieldPathResolver.IsReservedFieldName(candidate))
        {
            candidate = $"custom_{candidate}";
            candidate = candidate.Length > 64 ? candidate[..64].TrimEnd('_') : candidate;
        }

        return ContactFieldPathResolver.IsValidCustomFieldKey(candidate) ? candidate : "custom_field";
    }

    private static string SanitizeToSnakeCase(string rawHeader)
    {
        var sb = new StringBuilder();
        var prevUnderscore = false;
        var prevWasLower = false;

        foreach (var ch in rawHeader.Trim())
        {
            if (char.IsAsciiLetterOrDigit(ch))
            {
                if (char.IsUpper(ch) && sb.Length > 0 && !prevUnderscore && prevWasLower)
                {
                    sb.Append('_');
                }

                sb.Append(char.ToLowerInvariant(ch));
                prevUnderscore = false;
                prevWasLower = char.IsLower(ch);
            }
            else if (!prevUnderscore && sb.Length > 0)
            {
                sb.Append('_');
                prevUnderscore = true;
                prevWasLower = false;
            }
        }

        return sb.ToString().Trim('_');
    }

    private async Task UpsertLearnedMappingsAsync(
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
            if (existing.IsUserConfirmed && !isUserConfirmed)
            {
                return;
            }

            existing.RawHeaderExample = mapping.CsvHeader.Trim();
            existing.TargetKind = mapping.TargetKind;
            existing.TargetFieldName = mapping.TargetFieldName.Trim();
            existing.SuggestedFieldType = mapping.SuggestedFieldType;
            existing.Embedding = vector;
            existing.IsUserConfirmed = existing.IsUserConfirmed || isUserConfirmed;
            existing.UpdatedAt = DateTimeOffset.UtcNow;
            return;
        }

        var created = new CsvColumnMappingVector
        {
            TenantId = tenantId,
            NormalizedHeader = normalized,
            RawHeaderExample = mapping.CsvHeader.Trim(),
            TargetKind = mapping.TargetKind,
            TargetFieldName = mapping.TargetFieldName.Trim(),
            SuggestedFieldType = mapping.SuggestedFieldType,
            Embedding = vector,
            IsUserConfirmed = isUserConfirmed,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        existingByNormalized[normalized] = created;
        await vectorDbContext.CsvColumnMappingVectors.AddAsync(created, cancellationToken);
    }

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

    private static string? GetFirstSampleValue(
        string header,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows) =>
        sampleRows
            .Select(r => r.TryGetValue(header, out var v) ? v : null)
            .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    private static string StripMarkdownCodeFence(string input)
    {
        var trimmed = input.Trim();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            return trimmed;
        }

        var firstNewline = trimmed.IndexOf('\n');
        if (firstNewline >= 0)
        {
            trimmed = trimmed[(firstNewline + 1)..];
        }

        var lastFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);
        if (lastFence >= 0)
        {
            trimmed = trimmed[..lastFence];
        }

        return trimmed.Trim();
    }

    private static double ComputeCosineSimilarity(float[] a, float[] b)
    {
        var len = Math.Min(a.Length, b.Length);
        double dot = 0;
        double normA = 0;
        double normB = 0;

        for (var i = 0; i < len; i++)
        {
            dot += (double)a[i] * b[i];
            normA += (double)a[i] * a[i];
            normB += (double)b[i] * b[i];
        }

        if (normA <= 0 || normB <= 0)
        {
            return 0.0;
        }

        return dot / (Math.Sqrt(normA) * Math.Sqrt(normB));
    }

    private sealed record AiMappingEnvelope(List<AiMappingRecord>? Mappings);

    private sealed record AiMappingRecord(
        string? CsvHeader,
        CsvTargetFieldKind TargetKind,
        string? TargetFieldName,
        ContactFieldType? SuggestedFieldType,
        double? Confidence,
        string? Reasoning);
}
