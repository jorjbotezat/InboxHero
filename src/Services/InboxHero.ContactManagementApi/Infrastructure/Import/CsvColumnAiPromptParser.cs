namespace InboxHero.ContactManagementApi.Infrastructure.Import;

internal static class CsvColumnAiPromptParser
{
    internal const string SystemPrompt =
        "You are a precise data-mapping assistant for a CRM contact importer. " +
        "Return ONLY a JSON array of objects, one for each CSV header, with keys: " +
        "csvHeader, targetKind (StandardField | ExistingCustomField | NewCustomField | Ignore), " +
        "targetFieldName, suggestedFieldType (String | Number | Date | Boolean | null), confidence (0.0 to 1.0), reasoning.";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    internal static string BuildPrompt(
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

    internal static List<CsvColumnMappingItem> ParseMappings(
        string? rawText,
        IReadOnlyList<string> expectedHeaders,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows,
        IReadOnlyDictionary<string, CustomFieldDefinition> existingCustomFields)
    {
        var records = DeserializeRecords(rawText);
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

    private static List<AiMappingRecord> DeserializeRecords(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return [];
        }

        var cleaned = StripMarkdownCodeFence(rawText);
        try
        {
            return cleaned.TrimStart().StartsWith('[')
                ? JsonSerializer.Deserialize<List<AiMappingRecord>>(cleaned, JsonOptions) ?? []
                : JsonSerializer.Deserialize<AiMappingEnvelope>(cleaned, JsonOptions)?.Mappings ?? [];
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
            return CsvColumnHeuristicMapper.HeuristicMap(header, sampleRows, existingCustomFields);
        }

        return CsvColumnHeuristicMapper.NormalizeMappingDecision(
            header,
            CsvColumnHeuristicMapper.GetFirstSampleValue(header, sampleRows),
            rec.TargetKind,
            rec.TargetFieldName,
            rec.SuggestedFieldType,
            rec.Confidence ?? 0.85,
            rec.Reasoning ?? "Mapped by Gemini AI",
            sampleRows,
            existingCustomFields);
    }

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

    private sealed record AiMappingEnvelope(List<AiMappingRecord>? Mappings);

    private sealed record AiMappingRecord(
        string? CsvHeader,
        CsvTargetFieldKind TargetKind,
        string? TargetFieldName,
        ContactFieldType? SuggestedFieldType,
        double? Confidence,
        string? Reasoning);
}
