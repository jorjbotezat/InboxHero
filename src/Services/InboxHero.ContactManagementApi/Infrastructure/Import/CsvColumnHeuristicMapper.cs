namespace InboxHero.ContactManagementApi.Infrastructure.Import;

internal static class CsvColumnHeuristicMapper
{
    private static readonly HashSet<string> StandardFieldNames =
    [
        with(StringComparer.OrdinalIgnoreCase),
        "email", "firstName", "lastName", "phoneNumber", "company", "jobTitle"
    ];

    internal static ContactFieldType InferFieldTypeFromSamples(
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

        if (values.All(IsFiniteNumber))
        {
            return ContactFieldType.Number;
        }

        return values.All(v => DateTimeOffset.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _))
            ? ContactFieldType.Date
            : ContactFieldType.String;
    }

    internal static string ToSafeCustomFieldKey(string rawHeader)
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

    internal static CsvColumnMappingItem HeuristicMap(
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

    internal static CsvColumnMappingItem NormalizeMappingDecision(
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

    internal static string? GetFirstSampleValue(
        string header,
        IReadOnlyList<IReadOnlyDictionary<string, string>> sampleRows) =>
        sampleRows
            .Select(r => r.TryGetValue(header, out var v) ? v : null)
            .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    private static bool IsFiniteNumber(string value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
        && !double.IsNaN(parsed)
        && !double.IsInfinity(parsed);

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
}
