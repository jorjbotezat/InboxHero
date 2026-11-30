namespace InboxHero.EmailTemplateService.Features.Templates;

public sealed record TemplateResponse(
    Guid Id,
    string Name,
    string? Subject,
    string? Description,
    bool IsDraft,
    bool IsDeleted,
    bool IsVisualTemplate,
    bool HasContent,
    string? DesignJsonBlobPath,
    string? ThumbnailUrl,
    DateTime CreatedAt,
    DateTime? LastModifiedAt,
    DateTime? PublishedAt)
{
    public TemplateResponse(EmailTemplate template) : this(
        template.Id,
        template.Name,
        template.Subject,
        template.Description,
        template.IsDraft,
        template.IsDeleted,
        template.DesignJsonBlobPath is not null,
        template.HasContent,
        template.DesignJsonBlobPath,
        template.ThumbnailBlobPath is not null
            ? $"/images/{template.TenantId}/templates/{template.Id}/thumbnail?v={(template.LastModifiedAt ?? template.CreatedAt).Ticks}"
            : null,
        template.CreatedAt,
        template.LastModifiedAt,
        template.PublishedAt)
    { }
}
