namespace InboxHero.SegmentationService.Infrastructure.AI;

public static class SegmentCriteriaAiValidator
{
    public const int MaxDepth = 2;
    public const int MaxLeaves = 15;

    public static SegmentAiValidationResult ValidateAndPrune(
        SegmentAiDraft? draft,
        IReadOnlyList<ResolvedCustomFieldItem> allowedCustomFields,
        IReadOnlyList<SegmentAiCandidateCampaign> allowedCampaigns)
    {
        var warnings = CollectInitialWarnings(draft?.Warnings);
        if (draft?.Criteria is null)
        {
            return new SegmentAiValidationResult(null, warnings, "AI did not produce any segment criteria.");
        }

        var state = new ValidationState(
            BuildCustomFieldLookup(allowedCustomFields),
            BuildCampaignLookup(allowedCampaigns),
            warnings);

        var validatedRoot = ValidateRoot(draft.Criteria, state);
        if (validatedRoot is null)
        {
            return new SegmentAiValidationResult(null, state.Warnings, BuildFailureReason(state.Warnings));
        }

        return new SegmentAiValidationResult(validatedRoot, state.Warnings, null);
    }

    private static List<string> CollectInitialWarnings(List<string>? initialWarnings) =>
        initialWarnings is null
            ? []
            : [.. initialWarnings.Where(w => !string.IsNullOrWhiteSpace(w)).Select(w => w.Trim())];

    private static Dictionary<string, ResolvedCustomFieldItem> BuildCustomFieldLookup(
        IReadOnlyList<ResolvedCustomFieldItem> allowedCustomFields)
    {
        Dictionary<string, ResolvedCustomFieldItem> lookup = [with(StringComparer.Ordinal)];
        foreach (var field in allowedCustomFields)
        {
            lookup.TryAdd(field.FieldPath, field);
        }

        return lookup;
    }

    private static Dictionary<Guid, SegmentAiCandidateCampaign> BuildCampaignLookup(
        IReadOnlyList<SegmentAiCandidateCampaign> allowedCampaigns)
    {
        Dictionary<Guid, SegmentAiCandidateCampaign> lookup = [];
        foreach (var campaign in allowedCampaigns)
        {
            lookup.TryAdd(campaign.CampaignId, campaign);
        }

        return lookup;
    }

    private static Criteria? ValidateRoot(Criteria root, ValidationState state)
    {
        if (root.IsLeaf)
        {
            var leaf = TryAddValidatedLeaf(root, state);
            return leaf is null ? null : new Criteria(segmentOperation: SegmentOperation.And, subCriteria: [leaf]);
        }

        return ValidateGroup(root, depth: 1, state);
    }

    private static Criteria? ValidateGroup(Criteria group, int depth, ValidationState state)
    {
        if (depth > MaxDepth)
        {
            state.Warnings.Add($"Pruned nested condition group exceeding maximum depth of {MaxDepth}.");
            return null;
        }

        var operation = group.SegmentOperation ?? SegmentOperation.And;
        if (group.SegmentOperation is null)
        {
            state.Warnings.Add("Condition group was missing a logical operator and defaulted to And.");
        }

        List<Criteria> children = [];
        foreach (var child in group.SubCriteria ?? [])
        {
            var validatedChild = child.IsLeaf
                ? TryAddValidatedLeaf(child, state)
                : ValidateGroup(child, depth + 1, state);

            if (validatedChild is not null)
            {
                children.Add(validatedChild);
            }
        }

        return NormalizeGroup(operation, children, depth);
    }

    private static Criteria? NormalizeGroup(SegmentOperation operation, List<Criteria> children, int depth)
    {
        if (children.Count == 0)
        {
            return null;
        }

        if (children.Count == 1 && (depth > 1 || !children[0].IsLeaf))
        {
            return children[0];
        }

        return new Criteria(segmentOperation: operation, subCriteria: children);
    }

    private static Criteria? TryAddValidatedLeaf(Criteria leaf, ValidationState state)
    {
        var validated = ValidateLeaf(leaf, state);
        if (validated is null)
        {
            return null;
        }

        if (state.LeafCount >= MaxLeaves)
        {
            if (!state.TruncationWarned)
            {
                state.Warnings.Add($"Exceeded maximum of {MaxLeaves} conditions; extra conditions were truncated.");
                state.TruncationWarned = true;
            }

            return null;
        }

        state.LeafCount++;
        return validated;
    }

    private static Criteria? ValidateLeaf(Criteria leaf, ValidationState state)
    {
        if (leaf.Operation is null || string.IsNullOrWhiteSpace(leaf.Value))
        {
            state.Warnings.Add("Pruned incomplete condition missing operation or value.");
            return null;
        }

        var operation = leaf.Operation.Value;
        var rawValue = leaf.Value.Trim();

        if (CampaignEngagementValueParser.IsEngagementOperation(operation))
        {
            return ValidateEngagementLeaf(operation, rawValue, state);
        }

        if (string.IsNullOrWhiteSpace(leaf.Field))
        {
            state.Warnings.Add("Pruned condition missing field path.");
            return null;
        }

        return ValidateContactFieldLeaf(leaf.Field.Trim(), operation, rawValue, state);
    }

    private static Criteria? ValidateEngagementLeaf(
        CriteriaOperation operation,
        string rawValue,
        ValidationState state)
    {
        if (CampaignEngagementValueParser.IsSpecificLinkOperation(operation))
        {
            return ValidateSpecificLinkLeaf(operation, rawValue, state);
        }

        if (!CampaignEngagementValueParser.TryParseCampaignId(rawValue, out var campaignDocId)
            || !Guid.TryParseExact(campaignDocId, "N", out var campaignId)
            || !state.CampaignsById.ContainsKey(campaignId))
        {
            state.Warnings.Add($"Pruned condition referencing unknown or unauthorized campaign '{rawValue}'.");
            return null;
        }

        return new Criteria(field: "id", value: campaignId.ToString("D"), operation: operation);
    }

    private static Criteria? ValidateSpecificLinkLeaf(
        CriteriaOperation operation,
        string rawValue,
        ValidationState state)
    {
        if (!CampaignEngagementValueParser.TryParseLinkInCampaign(rawValue, out var campaignDocId, out var linkLookupDocId))
        {
            state.Warnings.Add($"Pruned condition with invalid campaign link reference '{rawValue}'.");
            return null;
        }

        var colonIndex = linkLookupDocId.IndexOf(':');
        if (!Guid.TryParseExact(campaignDocId, "N", out var campaignId)
            || colonIndex < 0
            || !Guid.TryParseExact(linkLookupDocId.AsSpan(colonIndex + 1), "N", out var linkId))
        {
            state.Warnings.Add($"Pruned condition with invalid campaign link reference '{rawValue}'.");
            return null;
        }

        if (!state.CampaignsById.TryGetValue(campaignId, out var campaign))
        {
            state.Warnings.Add($"Pruned condition referencing unknown or unauthorized campaign '{campaignId:D}'.");
            return null;
        }

        if (!campaign.Links.Any(l => l.LinkId == linkId))
        {
            state.Warnings.Add($"Pruned condition referencing unknown link '{linkId:D}' for campaign '{campaign.CampaignName}'.");
            return null;
        }

        return new Criteria(field: "id", value: $"{campaignId:D}:{linkId:D}", operation: operation);
    }

    private static Criteria? ValidateContactFieldLeaf(
        string field,
        CriteriaOperation operation,
        string rawValue,
        ValidationState state)
    {
        if (!ContactFieldPathResolver.TryResolveFieldType(field, out var fieldType))
        {
            state.Warnings.Add($"Pruned condition with unsupported field '{field}'.");
            return null;
        }

        if (field.StartsWith("customFields.", StringComparison.Ordinal)
            && (!state.CustomFieldsByPath.TryGetValue(field, out var allowedField) || allowedField.Type != fieldType))
        {
            state.Warnings.Add($"Pruned condition referencing unknown custom field '{field}'.");
            return null;
        }

        if (!TryValidateTypedValue(field, operation, rawValue, fieldType, out var normalizedValue, out var error))
        {
            state.Warnings.Add(error!);
            return null;
        }

        return new Criteria(field: field, value: normalizedValue, operation: operation);
    }

    private static bool TryValidateTypedValue(
        string field,
        CriteriaOperation operation,
        string rawValue,
        ContactFieldType fieldType,
        out string normalizedValue,
        out string? error)
    {
        normalizedValue = rawValue;
        error = null;

        switch (fieldType)
        {
            case ContactFieldType.String:
                if (operation is CriteriaOperation.Equals or CriteriaOperation.NotEquals or CriteriaOperation.Contains)
                {
                    return true;
                }

                error = $"Pruned condition: operation '{operation}' is not supported for String field '{field}'.";
                return false;

            case ContactFieldType.Number:
                return TryValidateNumericValue(field, operation, rawValue, out error);

            case ContactFieldType.Date:
                return TryValidateDateValue(field, operation, rawValue, out error);

            case ContactFieldType.Boolean:
                return TryValidateBooleanValue(field, operation, rawValue, out normalizedValue, out error);

            default:
                error = $"Pruned condition with unsupported field type for '{field}'.";
                return false;
        }
    }

    private static bool TryValidateNumericValue(
        string field,
        CriteriaOperation operation,
        string rawValue,
        out string? error)
    {
        if (operation is not (CriteriaOperation.Equals or CriteriaOperation.NotEquals or CriteriaOperation.GreaterThan or CriteriaOperation.LessThan))
        {
            error = $"Pruned condition: operation '{operation}' is not supported for Number field '{field}'.";
            return false;
        }

        if (!double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var num) || !double.IsFinite(num))
        {
            error = $"Pruned condition: '{rawValue}' is not a valid number for field '{field}'.";
            return false;
        }

        error = null;
        return true;
    }

    private static bool TryValidateDateValue(
        string field,
        CriteriaOperation operation,
        string rawValue,
        out string? error)
    {
        if (operation is not (CriteriaOperation.Equals or CriteriaOperation.NotEquals or CriteriaOperation.GreaterThan or CriteriaOperation.LessThan))
        {
            error = $"Pruned condition: operation '{operation}' is not supported for Date field '{field}'.";
            return false;
        }

        if (!DateTimeOffset.TryParse(rawValue, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _))
        {
            error = $"Pruned condition: '{rawValue}' is not a valid ISO-8601 date for field '{field}'.";
            return false;
        }

        error = null;
        return true;
    }

    private static bool TryValidateBooleanValue(
        string field,
        CriteriaOperation operation,
        string rawValue,
        out string normalizedValue,
        out string? error)
    {
        normalizedValue = rawValue;
        if (operation is not (CriteriaOperation.Equals or CriteriaOperation.NotEquals))
        {
            error = $"Pruned condition: operation '{operation}' is not supported for Boolean field '{field}'.";
            return false;
        }

        if (!bool.TryParse(rawValue, out var boolVal))
        {
            error = $"Pruned condition: '{rawValue}' is not a valid boolean for field '{field}'.";
            return false;
        }

        normalizedValue = boolVal ? "true" : "false";
        error = null;
        return true;
    }

    private static string BuildFailureReason(List<string> warnings) =>
        warnings.Count > 0
            ? $"No valid segment criteria remained after validation. {string.Join(" ", warnings)}"
            : "No valid segment criteria could be generated from the prompt.";

    private sealed class ValidationState(
        Dictionary<string, ResolvedCustomFieldItem> customFieldsByPath,
        Dictionary<Guid, SegmentAiCandidateCampaign> campaignsById,
        List<string> warnings)
    {
        public Dictionary<string, ResolvedCustomFieldItem> CustomFieldsByPath { get; } = customFieldsByPath;
        public Dictionary<Guid, SegmentAiCandidateCampaign> CampaignsById { get; } = campaignsById;
        public List<string> Warnings { get; } = warnings;
        public int LeafCount { get; set; }
        public bool TruncationWarned { get; set; }
    }
}
