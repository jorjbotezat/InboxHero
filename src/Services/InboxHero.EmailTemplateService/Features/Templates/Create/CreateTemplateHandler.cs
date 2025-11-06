namespace InboxHero.EmailTemplateService.Features.Templates.Create;

public sealed record CreateTemplateCommand(
    Guid TenantId,
    string Name,
    string? Subject,
    string? Description,
    bool IsBeeFreeTemplate,
    bool IsDraft = true) : IRequest<EmailTemplate>;

internal sealed class CreateTemplateHandler(
    EmailTemplateDbContext dbContext,
    ILogger<CreateTemplateHandler> logger) : IRequestHandler<CreateTemplateCommand, EmailTemplate>
{
    public async Task<EmailTemplate> Handle(CreateTemplateCommand request, CancellationToken cancellationToken)
    {
        // Create domain entity (metadata only, no content yet)
        var template = request.IsBeeFreeTemplate
            ? EmailTemplate.CreateFromBeeFree(
                request.TenantId,
                request.Name,
                request.Subject,
                request.Description,
                request.IsDraft)
            : EmailTemplate.CreateFromHtml(
                request.TenantId,
                request.Name,
                request.Subject,
                request.Description,
                request.IsDraft);

        dbContext.EmailTemplates.Add(template);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Created email template. TenantId={TenantId}, TemplateId={TemplateId}, Name={Name}",
            template.TenantId,
            template.Id,
            template.Name);

        return template;
    }
}
