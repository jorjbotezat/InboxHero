namespace InboxHero.TemplateCatalogService.Features.Catalog.Get;

public sealed record GetCatalogTemplateQuery(Guid TemplateId) : IRequest<CatalogTemplateResponse>;

internal sealed class GetCatalogTemplateQueryHandler(TemplateCatalogDbContext dbContext)
    : IRequestHandler<GetCatalogTemplateQuery, CatalogTemplateResponse>
{
    public async Task<CatalogTemplateResponse> Handle(GetCatalogTemplateQuery request, CancellationToken cancellationToken)
    {
        var template = await dbContext.CatalogTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == request.TemplateId, cancellationToken);

        if (template is null)
        {
            throw new NotFoundException($"Catalog template with ID {request.TemplateId} was not found.");
        }

        return new CatalogTemplateResponse(template);
    }
}
