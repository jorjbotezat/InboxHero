namespace InboxHero.EmailTemplateService.Features.Templates;

public sealed record TemplateResponse(
    Guid Id,
    string Name,
    string? Subject,
    string? Description,
    bool IsDraft,
    bool IsDeleted,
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
        false, // Content uploaded separately
        template.DesignJsonBlobPath,
        template.CreatedAt,
        template.LastModifiedAt,
        template.PublishedAt)
    { }
}
