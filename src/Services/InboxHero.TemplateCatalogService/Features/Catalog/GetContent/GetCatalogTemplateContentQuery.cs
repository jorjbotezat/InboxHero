namespace InboxHero.TemplateCatalogService.Features.Catalog.GetContent;

public sealed record GetCatalogTemplateContentQuery(Guid TemplateId) : IRequest<CatalogTemplateContentResponse>;

internal sealed class GetCatalogTemplateContentQueryHandler(
    TemplateCatalogDbContext dbContext,
    ICatalogStorageService storageService)
    : IRequestHandler<GetCatalogTemplateContentQuery, CatalogTemplateContentResponse>
{
    public async Task<CatalogTemplateContentResponse> Handle(GetCatalogTemplateContentQuery request, CancellationToken cancellationToken)
    {
        var exists = await dbContext.CatalogTemplates
            .AsNoTracking()
            .AnyAsync(t => t.Id == request.TemplateId, cancellationToken);

        if (!exists)
        {
            throw new NotFoundException($"Catalog template with ID {request.TemplateId} was not found.");
        }

        var html = await storageService.GetHtmlAsync(request.TemplateId, cancellationToken);
        var designJson = await storageService.GetDesignJsonAsync(request.TemplateId, cancellationToken);

        return new CatalogTemplateContentResponse(html, designJson);
    }
}
