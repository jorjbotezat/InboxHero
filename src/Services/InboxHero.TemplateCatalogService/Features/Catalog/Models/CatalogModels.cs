namespace InboxHero.TemplateCatalogService.Features.Catalog.Models;

public sealed record CatalogTemplateResponse(
    Guid Id,
    string Slug,
    string Name,
    string Category,
    string? Subject,
    string? Description,
    string HtmlBlobPath,
    string DesignJsonBlobPath,
    bool HasContent,
    bool IsActive,
    DateTime CreatedAt,
    DateTime? LastModifiedAt)
{
    public CatalogTemplateResponse(CatalogTemplate template) : this(
        template.Id,
        template.Slug,
        template.Name,
        template.Category,
        template.Subject,
        template.Description,
        template.HtmlBlobPath,
        template.DesignJsonBlobPath,
        template.HasContent,
        template.IsActive,
        template.CreatedAt,
        template.LastModifiedAt)
    { }
}

public sealed record CatalogTemplateContentResponse(
    string Html,
    string? DesignJson);

public sealed record CreateCatalogTemplateRequest(
    [Required(ErrorMessage = "Slug is required")]
    [MaxLength(100, ErrorMessage = "Slug cannot exceed 100 characters")]
    string Slug,
    [Required(ErrorMessage = "Name is required")]
    [MaxLength(200, ErrorMessage = "Name cannot exceed 200 characters")]
    string Name,
    [Required(ErrorMessage = "Category is required")]
    [MaxLength(100, ErrorMessage = "Category cannot exceed 100 characters")]
    string Category,
    [MaxLength(500, ErrorMessage = "Subject cannot exceed 500 characters")]
    string? Subject = null,
    [MaxLength(1000, ErrorMessage = "Description cannot exceed 1000 characters")]
    string? Description = null);

public sealed record UpdateCatalogTemplateRequest(
    [Required(ErrorMessage = "Name is required")]
    [MaxLength(200, ErrorMessage = "Name cannot exceed 200 characters")]
    string Name,
    [Required(ErrorMessage = "Category is required")]
    [MaxLength(100, ErrorMessage = "Category cannot exceed 100 characters")]
    string Category,
    [MaxLength(500, ErrorMessage = "Subject cannot exceed 500 characters")]
    string? Subject = null,
    [MaxLength(1000, ErrorMessage = "Description cannot exceed 1000 characters")]
    string? Description = null);

public sealed record UploadCatalogTemplateContentRequest(
    [Required(ErrorMessage = "HTML content is required")]
    [ValidHtml]
    string Html,
    [ValidJson]
    string? DesignJson = null);

public sealed record SeedCatalogResponse(
    int SeededCount,
    IReadOnlyList<string> Slugs);

public sealed record TemplateSeedMetadata(
    Guid? Id,
    string Slug,
    string Name,
    string Category,
    string? Subject,
    string? Description);
