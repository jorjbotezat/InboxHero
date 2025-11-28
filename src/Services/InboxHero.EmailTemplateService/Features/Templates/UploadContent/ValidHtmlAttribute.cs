using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace InboxHero.EmailTemplateService.Features.Templates.UploadContent;

/// <summary>
/// Validates that the content is valid HTML without script tags
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter, AllowMultiple = false)]
public sealed partial class ValidHtmlAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is null)
        {
            return new ValidationResult("HTML content cannot be null");
        }

        if (value is not string html)
        {
            return new ValidationResult("HTML content must be a string");
        }

        if (string.IsNullOrWhiteSpace(html))
        {
            return new ValidationResult("HTML content cannot be empty");
        }

        // Check for script tags (case-insensitive)
        if (ContainsScriptTag(html))
        {
            return new ValidationResult("HTML content cannot contain script tags");
        }

        // Check for inline event handlers (onclick, onload, etc.)
        if (ContainsInlineEventHandler(html))
        {
            return new ValidationResult("HTML content cannot contain inline event handlers (onclick, onload, etc.)");
        }

        // Check for javascript: protocol in attributes
        if (ContainsJavaScriptProtocol(html))
        {
            return new ValidationResult("HTML content cannot contain javascript: protocol in attributes");
        }

        // Basic HTML structure validation - must contain at least one HTML tag
        if (!ContainsHtmlTags(html))
        {
            return new ValidationResult("Content must contain valid HTML tags");
        }

        return ValidationResult.Success;
    }

    private static bool ContainsScriptTag(string html)
    {
        return ScriptTagRegex().IsMatch(html);
    }

    private static bool ContainsInlineEventHandler(string html)
    {
        return InlineEventHandlerRegex().IsMatch(html);
    }

    private static bool ContainsJavaScriptProtocol(string html)
    {
        return JavaScriptProtocolRegex().IsMatch(html);
    }

    private static bool ContainsHtmlTags(string html)
    {
        return HtmlTagRegex().IsMatch(html);
    }

    [GeneratedRegex(@"<script[\s>].*?</script>", RegexOptions.IgnoreCase | RegexOptions.Singleline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ScriptTagRegex();

    [GeneratedRegex(@"\bon\w+\s*=", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex InlineEventHandlerRegex();

    [GeneratedRegex(@"javascript\s*:", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex JavaScriptProtocolRegex();

    [GeneratedRegex(@"<[a-zA-Z][\w-]*(?:\s+[^>]*)?>", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HtmlTagRegex();
}
