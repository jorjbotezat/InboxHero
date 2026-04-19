namespace InboxHero.EmailTemplateService.Features.Templates.GetContent;

public sealed record GetTemplateContentQuery(Guid TenantId, Guid TemplateId) : IRequest<TemplateContentResponse>;

internal sealed class GetTemplateContentQueryHandler(
    EmailTemplateDbContext dbContext,
    ITemplateStorageService storageService) : IRequestHandler<GetTemplateContentQuery, TemplateContentResponse>
{
    public async Task<TemplateContentResponse> Handle(GetTemplateContentQuery request, CancellationToken cancellationToken)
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

        var html = await storageService.GetHtmlAsync(
            template.TenantId,
            template.Id,
            cancellationToken);

        var designJson = await storageService.GetDesignJsonAsync(
            template.TenantId,
            template.Id,
            cancellationToken);

        return new TemplateContentResponse(html, designJson);
    }
}
