using System.ComponentModel.DataAnnotations;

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
            // Leaf node validation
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

            // Validate value for numeric operations
            if (criteria.Operation is CriteriaOperation.GreaterThan or CriteriaOperation.LessThan)
            {
                if (!double.TryParse(criteria.Value, out _))
                {
                    return new ValidationResult($"Criteria value must be a valid number for {criteria.Operation} operation");
                }
            }

            return ValidationResult.Success;
        }
        else
        {
            // Group node validation
            if (criteria.SegmentOperation is null)
            {
                return new ValidationResult("Segment operation is required for group nodes");
            }

            if (criteria.SubCriteria is null || criteria.SubCriteria.Count == 0)
            {
                return new ValidationResult("Group criteria must have at least one sub-criteria");
            }

            // Recursively validate sub-criteria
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
