namespace InboxHero.Shared.Contracts.Segments;

public static class ContactCriteriaEvaluator
{
    public static bool IsBehavioralOperation(SegmentCriteriaOperation operation) =>
        operation is SegmentCriteriaOperation.HasOpenedCampaign
            or SegmentCriteriaOperation.HasNotOpenedCampaign
            or SegmentCriteriaOperation.HasClickedLink
            or SegmentCriteriaOperation.HasNotClickedLink
            or SegmentCriteriaOperation.HasClickedSpecificLink
            or SegmentCriteriaOperation.HasNotClickedSpecificLink
            or SegmentCriteriaOperation.HasFailedCampaignDelivery;

    public static bool ContainsBehavioralCriteria(SegmentCriteria criteria)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        if (criteria.IsLeaf)
        {
            return criteria.Operation is { } op && IsBehavioralOperation(op);
        }

        return criteria.SubCriteria!.Any(ContainsBehavioralCriteria);
    }

    public static bool Evaluate(ContactSearchDocument contact, SegmentCriteria criteria)
    {
        ArgumentNullException.ThrowIfNull(contact);
        ArgumentNullException.ThrowIfNull(criteria);

        if (!criteria.IsLeaf)
        {
            return EvaluateGroup(contact, criteria);
        }

        return EvaluateLeaf(contact, criteria);
    }

    public static async ValueTask<bool> EvaluateAsync(
        ContactSearchDocument contact,
        SegmentCriteria criteria,
        Func<SegmentCriteriaOperation, string, CancellationToken, ValueTask<bool>>? behavioralEvaluator,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contact);
        ArgumentNullException.ThrowIfNull(criteria);

        if (!criteria.IsLeaf)
        {
            return await EvaluateGroupAsync(contact, criteria, behavioralEvaluator, cancellationToken).ConfigureAwait(false);
        }

        if (criteria.Operation is { } op && IsBehavioralOperation(op))
        {
            return behavioralEvaluator is not null &&
                !string.IsNullOrWhiteSpace(criteria.Value) &&
                await behavioralEvaluator(op, criteria.Value, cancellationToken).ConfigureAwait(false);
        }

        return EvaluateLeaf(contact, criteria);
    }

    private static bool EvaluateGroup(ContactSearchDocument contact, SegmentCriteria criteria)
    {
        var isOr = criteria.SegmentOperation == SegmentLogicalOperation.Or;
        foreach (var child in criteria.SubCriteria!)
        {
            var matched = Evaluate(contact, child);
            if (isOr && matched)
            {
                return true;
            }

            if (!isOr && !matched)
            {
                return false;
            }
        }

        return !isOr;
    }

    private static async ValueTask<bool> EvaluateGroupAsync(
        ContactSearchDocument contact,
        SegmentCriteria criteria,
        Func<SegmentCriteriaOperation, string, CancellationToken, ValueTask<bool>>? behavioralEvaluator,
        CancellationToken cancellationToken)
    {
        var isOr = criteria.SegmentOperation == SegmentLogicalOperation.Or;
        foreach (var child in criteria.SubCriteria!)
        {
            var matched = await EvaluateAsync(contact, child, behavioralEvaluator, cancellationToken).ConfigureAwait(false);
            if (isOr && matched)
            {
                return true;
            }

            if (!isOr && !matched)
            {
                return false;
            }
        }

        return !isOr;
    }

    private static bool EvaluateLeaf(ContactSearchDocument contact, SegmentCriteria criteria)
    {
        if (criteria.Operation is not { } operation ||
            IsBehavioralOperation(operation) ||
            string.IsNullOrWhiteSpace(criteria.Field) ||
            criteria.Value is null)
        {
            return false;
        }

        if (!ContactFieldPathResolver.TryResolveFieldType(criteria.Field, out var fieldType))
        {
            fieldType = ContactFieldType.String;
        }

        return fieldType switch
        {
            ContactFieldType.Number => EvaluateNumber(TryGetNumberValue(contact, criteria.Field), operation, criteria.Value),
            ContactFieldType.Boolean => EvaluateBoolean(TryGetBooleanValue(contact, criteria.Field), operation, criteria.Value),
            ContactFieldType.Date => EvaluateDate(TryGetDateValue(contact, criteria.Field), operation, criteria.Value),
            _ => EvaluateString(TryGetStringValue(contact, criteria.Field), operation, criteria.Value)
        };
    }

    private static bool EvaluateString(string? actual, SegmentCriteriaOperation operation, string expected) =>
        operation switch
        {
            SegmentCriteriaOperation.Equals => actual is not null && string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase),
            SegmentCriteriaOperation.NotEquals => actual is null || !string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase),
            SegmentCriteriaOperation.Contains => actual is not null && actual.Contains(expected, StringComparison.OrdinalIgnoreCase),
            _ => false
        };

    private static bool EvaluateNumber(double? actual, SegmentCriteriaOperation operation, string expectedRaw)
    {
        if (!double.TryParse(expectedRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out var expected))
        {
            return false;
        }

        return operation switch
        {
            SegmentCriteriaOperation.Equals => actual.HasValue && Math.Abs(actual.Value - expected) < 1e-9,
            SegmentCriteriaOperation.NotEquals => !actual.HasValue || Math.Abs(actual.Value - expected) >= 1e-9,
            SegmentCriteriaOperation.GreaterThan => actual.HasValue && actual.Value > expected,
            SegmentCriteriaOperation.LessThan => actual.HasValue && actual.Value < expected,
            _ => false
        };
    }

    private static bool EvaluateBoolean(bool? actual, SegmentCriteriaOperation operation, string expectedRaw)
    {
        if (!bool.TryParse(expectedRaw, out var expected))
        {
            return false;
        }

        return operation switch
        {
            SegmentCriteriaOperation.Equals => actual.HasValue && actual.Value == expected,
            SegmentCriteriaOperation.NotEquals => !actual.HasValue || actual.Value != expected,
            _ => false
        };
    }

    private static bool EvaluateDate(DateTimeOffset? actual, SegmentCriteriaOperation operation, string expectedRaw)
    {
        if (!DateTimeOffset.TryParse(
                expectedRaw,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var expected))
        {
            return false;
        }

        var expectedUtc = expected.ToUniversalTime();
        return operation switch
        {
            SegmentCriteriaOperation.Equals => actual.HasValue && actual.Value.ToUniversalTime() == expectedUtc,
            SegmentCriteriaOperation.NotEquals => !actual.HasValue || actual.Value.ToUniversalTime() != expectedUtc,
            SegmentCriteriaOperation.GreaterThan => actual.HasValue && actual.Value.ToUniversalTime() > expectedUtc,
            SegmentCriteriaOperation.LessThan => actual.HasValue && actual.Value.ToUniversalTime() < expectedUtc,
            _ => false
        };
    }

    private static string? TryGetStringValue(ContactSearchDocument contact, string fieldPath)
    {
        if (fieldPath.StartsWith(ContactFieldPathResolver.CustomStringPrefix, StringComparison.Ordinal))
        {
            var key = fieldPath[ContactFieldPathResolver.CustomStringPrefix.Length..];
            return contact.CustomFields?.Strings is not null && contact.CustomFields.Strings.TryGetValue(key, out var val)
                ? val
                : null;
        }

        return fieldPath switch
        {
            "email" => contact.Email,
            "firstName" => contact.FirstName,
            "lastName" => contact.LastName,
            "phoneNumber" => contact.PhoneNumber,
            "company" => contact.Company,
            "jobTitle" => contact.JobTitle,
            _ => null
        };
    }

    private static double? TryGetNumberValue(ContactSearchDocument contact, string fieldPath)
    {
        if (!fieldPath.StartsWith(ContactFieldPathResolver.CustomNumberPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var key = fieldPath[ContactFieldPathResolver.CustomNumberPrefix.Length..];
        return contact.CustomFields?.Numbers is not null && contact.CustomFields.Numbers.TryGetValue(key, out var val)
            ? val
            : null;
    }

    private static bool? TryGetBooleanValue(ContactSearchDocument contact, string fieldPath)
    {
        if (!fieldPath.StartsWith(ContactFieldPathResolver.CustomBooleanPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var key = fieldPath[ContactFieldPathResolver.CustomBooleanPrefix.Length..];
        return contact.CustomFields?.Booleans is not null && contact.CustomFields.Booleans.TryGetValue(key, out var val)
            ? val
            : null;
    }

    private static DateTimeOffset? TryGetDateValue(ContactSearchDocument contact, string fieldPath)
    {
        if (fieldPath.StartsWith(ContactFieldPathResolver.CustomDatePrefix, StringComparison.Ordinal))
        {
            var key = fieldPath[ContactFieldPathResolver.CustomDatePrefix.Length..];
            return contact.CustomFields?.Dates is not null && contact.CustomFields.Dates.TryGetValue(key, out var val)
                ? val
                : null;
        }

        return fieldPath switch
        {
            "createdAt" => new DateTimeOffset(DateTime.SpecifyKind(contact.CreatedAt, DateTimeKind.Utc)),
            "lastModifiedAt" => contact.LastModifiedAt.HasValue
                ? new DateTimeOffset(DateTime.SpecifyKind(contact.LastModifiedAt.Value, DateTimeKind.Utc))
                : null,
            _ => null
        };
    }
}
