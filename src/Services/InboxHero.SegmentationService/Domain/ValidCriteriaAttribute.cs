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

    private static ValidationResult? ValidateCriteria(Criteria criteria)
    {
        if (criteria.IsLeaf)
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

            // Engagement operations use campaign/link lookup IDs and do not target a contact field path directly
            if (operation is CriteriaOperation.HasOpenedCampaign
                or CriteriaOperation.HasNotOpenedCampaign
                or CriteriaOperation.HasClickedLink
                or CriteriaOperation.HasNotClickedLink)
            {
                return ValidationResult.Success;
            }

            if (!ContactFieldPathResolver.TryResolveFieldType(criteria.Field, out var fieldType))
            {
                return new ValidationResult($"Unsupported or invalid criteria field '{criteria.Field}'");
            }

            switch (fieldType)
            {
                case ContactFieldType.String:
                    if (operation is not (CriteriaOperation.Equals or CriteriaOperation.NotEquals or CriteriaOperation.Contains))
                    {
                        return new ValidationResult($"Operation '{operation}' is not supported for String field '{criteria.Field}'");
                    }
                    break;

                case ContactFieldType.Number:
                    if (operation is not (CriteriaOperation.Equals or CriteriaOperation.NotEquals or CriteriaOperation.GreaterThan or CriteriaOperation.LessThan))
                    {
                        return new ValidationResult($"Operation '{operation}' is not supported for Number field '{criteria.Field}'");
                    }

                    if (!double.TryParse(criteria.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var num) ||
                        double.IsNaN(num) ||
                        double.IsInfinity(num))
                    {
                        return new ValidationResult($"Criteria value must be a valid number for field '{criteria.Field}'");
                    }
                    break;

                case ContactFieldType.Date:
                    if (operation is not (CriteriaOperation.Equals or CriteriaOperation.NotEquals or CriteriaOperation.GreaterThan or CriteriaOperation.LessThan))
                    {
                        return new ValidationResult($"Operation '{operation}' is not supported for Date field '{criteria.Field}'");
                    }

                    if (!DateTimeOffset.TryParse(criteria.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _))
                    {
                        return new ValidationResult($"Criteria value must be a valid ISO-8601 date for field '{criteria.Field}'");
                    }
                    break;

                case ContactFieldType.Boolean:
                    if (operation is not (CriteriaOperation.Equals or CriteriaOperation.NotEquals))
                    {
                        return new ValidationResult($"Operation '{operation}' is not supported for Boolean field '{criteria.Field}'");
                    }

                    if (!bool.TryParse(criteria.Value, out _))
                    {
                        return new ValidationResult($"Criteria value must be a valid boolean ('true' or 'false') for field '{criteria.Field}'");
                    }
                    break;
            }

            return ValidationResult.Success;
        }
        else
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
    }
}
