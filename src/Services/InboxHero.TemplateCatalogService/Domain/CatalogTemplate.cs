using System.Text.RegularExpressions;
using ValidationException = InboxHero.Shared.Exceptions.ValidationException;

namespace InboxHero.TemplateCatalogService.Domain;

public sealed partial class CatalogTemplate : AuditableEntity, IAggregateRoot
{
    public string Slug { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string Category { get; private set; } = null!;
    public string? Subject { get; private set; }
    public string? Description { get; private set; }
    public string HtmlBlobPath { get; private set; } = null!;
    public string DesignJsonBlobPath { get; private set; } = null!;
    public bool HasContent { get; private set; }
    public bool IsActive { get; private set; } = true;

    // EF Core constructor
    private CatalogTemplate() { }

    private CatalogTemplate(
        string slug,
        string name,
        string category,
        string? subject,
        string? description,
        Guid? id)
    {
        if (id.HasValue && id.Value != Guid.Empty)
        {
            Id = id.Value;
        }

        SetSlug(slug);
        SetName(name);
        SetCategory(category);
        Subject = string.IsNullOrWhiteSpace(subject) ? null : subject.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();

        HtmlBlobPath = BuildHtmlBlobPath(Id);
        DesignJsonBlobPath = BuildDesignJsonBlobPath(Id);
    }

    public static CatalogTemplate Create(
        string slug,
        string name,
        string category,
        string? subject = null,
        string? description = null,
        Guid? id = null)
    {
        return new CatalogTemplate(slug, name, category, subject, description, id);
    }

    public void UpdateMetadata(string name, string category, string? subject, string? description)
    {
        SetName(name);
        SetCategory(category);
        Subject = string.IsNullOrWhiteSpace(subject) ? null : subject.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        LastModifiedAt = DateTime.UtcNow;
    }

    public void MarkContentUpdated()
    {
        HasContent = true;
        LastModifiedAt = DateTime.UtcNow;
    }

    public void SetActive(bool isActive)
    {
        IsActive = isActive;
        LastModifiedAt = DateTime.UtcNow;
    }

    public static string BuildHtmlBlobPath(Guid templateId) => $"catalog/{templateId}/template.html";

    public static string BuildDesignJsonBlobPath(Guid templateId) => $"catalog/{templateId}/template.json";

    public static string NormalizeSlug(string rawSlug)
    {
        if (string.IsNullOrWhiteSpace(rawSlug))
        {
            throw new ValidationException(nameof(Slug), "Slug cannot be empty");
        }

        var trimmed = rawSlug.Trim().ToLowerInvariant();
        var cleaned = SlugCleaningRegex().Replace(trimmed, "-");
        var normalized = HyphenCollapseRegex().Replace(cleaned, "-").Trim('-');

        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new ValidationException(nameof(Slug), "Normalized slug cannot be empty");
        }

        if (normalized.Length > 100)
        {
            throw new ValidationException(nameof(Slug), "Slug cannot exceed 100 characters");
        }

        return normalized;
    }

    private void SetSlug(string slug)
    {
        Slug = NormalizeSlug(slug);
    }

    private void SetName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ValidationException(nameof(Name), "Name cannot be empty");
        }

        var trimmed = name.Trim();
        if (trimmed.Length > 200)
        {
            throw new ValidationException(nameof(Name), "Name cannot exceed 200 characters");
        }

        Name = trimmed;
    }

    private void SetCategory(string category)
    {
        if (string.IsNullOrWhiteSpace(category))
        {
            throw new ValidationException(nameof(Category), "Category cannot be empty");
        }

        var trimmed = category.Trim();
        if (trimmed.Length > 100)
        {
            throw new ValidationException(nameof(Category), "Category cannot exceed 100 characters");
        }

        Category = trimmed;
    }

    [GeneratedRegex(@"[^a-z0-9\-]+", RegexOptions.Compiled)]
    private static partial Regex SlugCleaningRegex();

    [GeneratedRegex(@"-+", RegexOptions.Compiled)]
    private static partial Regex HyphenCollapseRegex();
}
