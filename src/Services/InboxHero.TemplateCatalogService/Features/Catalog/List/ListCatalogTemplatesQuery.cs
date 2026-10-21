namespace InboxHero.TemplateCatalogService.Features.Catalog.List;

public sealed record ListCatalogTemplatesQuery(
    int Page,
    int PageSize,
    string? Category = null) : IRequest<PaginatedResult<CatalogTemplateResponse>>;

internal sealed class ListCatalogTemplatesQueryHandler(TemplateCatalogDbContext dbContext)
    : IRequestHandler<ListCatalogTemplatesQuery, PaginatedResult<CatalogTemplateResponse>>
{
    public async Task<PaginatedResult<CatalogTemplateResponse>> Handle(ListCatalogTemplatesQuery request, CancellationToken cancellationToken)
    {
        var page = request.Page < 1 ? 1 : request.Page;
        var pageSize = request.PageSize < 1 ? 10 : (request.PageSize > 100 ? 100 : request.PageSize);

        var query = dbContext.CatalogTemplates
            .AsNoTracking()
            .Where(t => t.IsActive);

        if (!string.IsNullOrWhiteSpace(request.Category) && !string.Equals(request.Category, "All", StringComparison.OrdinalIgnoreCase))
        {
            var category = request.Category.Trim();
            query = query.Where(t => EF.Functions.ILike(t.Category, category));
        }

        var total = await query.LongCountAsync(cancellationToken);

        if (total == 0)
        {
            return PaginatedResult<CatalogTemplateResponse>.Empty(page, pageSize);
        }

        var skip = (page - 1) * pageSize;
        if (skip >= total)
        {
            return PaginatedResult<CatalogTemplateResponse>.Empty(page, pageSize);
        }

        var items = await query
            .OrderByDescending(t => t.CreatedAt)
            .ThenBy(t => t.Id)
            .Skip(skip)
            .Take(pageSize)
            .Select(t => new CatalogTemplateResponse(t))
            .ToListAsync(cancellationToken);

        return PaginatedResult<CatalogTemplateResponse>.Create(items, page, pageSize, total);
    }
}
