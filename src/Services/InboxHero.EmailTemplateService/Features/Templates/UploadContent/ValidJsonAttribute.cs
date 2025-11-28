using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace InboxHero.EmailTemplateService.Features.Templates.UploadContent;

/// <summary>
/// Validates that the content is well-formatted JSON
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter, AllowMultiple = false)]
public sealed class ValidJsonAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        // null or empty is allowed (it's optional)
        if (value is null || (value is string str && string.IsNullOrWhiteSpace(str)))
        {
            return ValidationResult.Success;
        }

        if (value is not string json)
        {
            return new ValidationResult("JSON content must be a string");
        }

        try
        {
            // Attempt to parse as JSON to validate format
            using var document = JsonDocument.Parse(json);
            
            // Optionally, you can add additional validation here
            // For example, check if it's an object or array
            if (document.RootElement.ValueKind is not JsonValueKind.Object and not JsonValueKind.Array)
            {
                return new ValidationResult("JSON content must be a valid JSON object or array");
            }

            return ValidationResult.Success;
        }
        catch (JsonException ex)
        {
            return new ValidationResult($"Invalid JSON format: {ex.Message}");
        }
    }
}
