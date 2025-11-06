namespace InboxHero.EmailTemplateService.Features.Templates.Get;

public sealed record GetTemplateQuery(Guid TenantId, Guid TemplateId) : IRequest<EmailTemplate>;

internal sealed class GetTemplateQueryHandler : IRequestHandler<GetTemplateQuery, EmailTemplate>
{
    private readonly EmailTemplateDbContext _dbContext;

    public GetTemplateQueryHandler(EmailTemplateDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<EmailTemplate> Handle(GetTemplateQuery request, CancellationToken cancellationToken)
    {
        var template = await _dbContext.EmailTemplates
            .FirstOrDefaultAsync(
                t => t.Id == request.TemplateId && t.TenantId == request.TenantId,
                cancellationToken);

        if (template is null)
            throw new NotFoundException($"Template with ID {request.TemplateId} not found");

        return template;
    }
}
