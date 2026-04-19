namespace InboxHero.EmailTemplateService.Features.Templates.Get;

public sealed record GetTemplateQuery(Guid TenantId, Guid TemplateId) : IRequest<EmailTemplate>;

internal sealed class GetTemplateQueryHandler(EmailTemplateDbContext dbContext) : IRequestHandler<GetTemplateQuery, EmailTemplate>
{
    public async Task<EmailTemplate> Handle(GetTemplateQuery request, CancellationToken cancellationToken)
    {
        var template = await dbContext.EmailTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(
                t => t.Id == request.TemplateId && t.TenantId == request.TenantId,
                cancellationToken);

        if (template is null)
        {
            throw new NotFoundException($"Template with ID {request.TemplateId} not found");
        }

        return template;
    }
}
