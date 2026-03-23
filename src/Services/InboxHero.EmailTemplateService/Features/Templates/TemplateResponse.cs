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
        false, // Content uploaded separately
        template.DesignJsonBlobPath,
        template.CreatedAt,
        template.LastModifiedAt,
        template.PublishedAt)
    { }
}
