using System.Globalization;

namespace InboxHero.SegmentationService.Domain;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter, AllowMultiple = false)]
public sealed class ValidCriteriaAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is null)
        {
            return new ValidationResult("Criteria cannot be null");
        }

        if (value is not Criteria criteria)
        {
            return new ValidationResult("Invalid criteria type");
        }

        return ValidateCriteria(criteria);
    }

    private static ValidationResult? ValidateCriteria(Criteria criteria) =>
        criteria.IsLeaf ? ValidateLeafCriteria(criteria) : ValidateGroupCriteria(criteria);

    private static ValidationResult? ValidateLeafCriteria(Criteria criteria)
    {
        if (string.IsNullOrWhiteSpace(criteria.Field))
        {
            return new ValidationResult("Criteria field is required for leaf nodes");
        }

        if (criteria.Operation is null)
        {
            return new ValidationResult("Criteria operation is required for leaf nodes");
        }

        if (string.IsNullOrWhiteSpace(criteria.Value))
        {
            return new ValidationResult("Criteria value is required for leaf nodes");
        }

        var operation = criteria.Operation.Value;
        if (TryValidateEngagementOperation(operation, criteria.Value, out var engagementValidation))
        {
            return engagementValidation;
        }

        if (!ContactFieldPathResolver.TryResolveFieldType(criteria.Field, out var fieldType))
        {
            return new ValidationResult($"Unsupported or invalid criteria field '{criteria.Field}'");
        }

        return ValidateTypedFieldCriteria(criteria.Field, criteria.Value, operation, fieldType);
    }

    private static ValidationResult? ValidateTypedFieldCriteria(
        string field,
        string value,
        CriteriaOperation operation,
        ContactFieldType fieldType)
    {
        switch (fieldType)
        {
            case ContactFieldType.String:
                return operation is CriteriaOperation.Equals or CriteriaOperation.NotEquals or CriteriaOperation.Contains
                    ? ValidationResult.Success
                    : new ValidationResult($"Operation '{operation}' is not supported for String field '{field}'");

            case ContactFieldType.Number:
                if (operation is not (CriteriaOperation.Equals or CriteriaOperation.NotEquals or CriteriaOperation.GreaterThan or CriteriaOperation.LessThan))
                {
                    return new ValidationResult($"Operation '{operation}' is not supported for Number field '{field}'");
                }

                return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var num) && !double.IsNaN(num) && !double.IsInfinity(num)
                    ? ValidationResult.Success
                    : new ValidationResult($"Criteria value must be a valid number for field '{field}'");

            case ContactFieldType.Date:
                if (operation is not (CriteriaOperation.Equals or CriteriaOperation.NotEquals or CriteriaOperation.GreaterThan or CriteriaOperation.LessThan))
                {
                    return new ValidationResult($"Operation '{operation}' is not supported for Date field '{field}'");
                }

                return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _)
                    ? ValidationResult.Success
                    : new ValidationResult($"Criteria value must be a valid ISO-8601 date for field '{field}'");

            case ContactFieldType.Boolean:
                if (operation is not (CriteriaOperation.Equals or CriteriaOperation.NotEquals))
                {
                    return new ValidationResult($"Operation '{operation}' is not supported for Boolean field '{field}'");
                }

                return bool.TryParse(value, out _)
                    ? ValidationResult.Success
                    : new ValidationResult($"Criteria value must be a valid boolean ('true' or 'false') for field '{field}'");

            default:
                return ValidationResult.Success;
        }
    }

    private static ValidationResult? ValidateGroupCriteria(Criteria criteria)
    {
        if (criteria.SegmentOperation is null)
        {
            return new ValidationResult("Segment operation is required for group nodes");
        }

        if (criteria.SubCriteria is null || criteria.SubCriteria.Count == 0)
        {
            return new ValidationResult("Group criteria must have at least one sub-criteria");
        }

        foreach (var subCriteria in criteria.SubCriteria)
        {
            var subResult = ValidateCriteria(subCriteria);
            if (subResult != ValidationResult.Success)
            {
                return subResult;
            }
        }

        return ValidationResult.Success;
    }

    private static bool TryValidateEngagementOperation(
        CriteriaOperation operation,
        string value,
        out ValidationResult? result)
    {
        switch (operation)
        {
            case CriteriaOperation.HasOpenedCampaign:
            case CriteriaOperation.HasNotOpenedCampaign:
            case CriteriaOperation.HasClickedLink:
            case CriteriaOperation.HasNotClickedLink:
            case CriteriaOperation.HasFailedCampaignDelivery:
                result = CampaignEngagementValueParser.TryParseCampaignId(value, out _)
                    ? ValidationResult.Success
                    : new ValidationResult($"Criteria value must be a valid Campaign ID for operation '{operation}'");
                return true;

            case CriteriaOperation.HasClickedSpecificLink:
            case CriteriaOperation.HasNotClickedSpecificLink:
                result = CampaignEngagementValueParser.TryParseLinkInCampaign(value, out _, out _)
                    ? ValidationResult.Success
                    : new ValidationResult($"Criteria value must be 'CampaignId:LinkId' for operation '{operation}'");
                return true;

            default:
                result = null;
                return false;
        }
    }
}
