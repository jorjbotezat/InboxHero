using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace InboxHero.TemplateCatalogService.Features.Catalog.List;

public sealed class ListCatalogTemplatesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/catalog/templates",
                async ([AsParameters] PaginationRequest pagination, string? category, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(pagination, category, sender, cancellationToken)
            )
            .RequireAuthorization()
            .Produces<PaginatedResult<CatalogTemplateResponse>>(StatusCodes.Status200OK)
            .WithTags("Catalog")
            .WithName(nameof(ListCatalogTemplatesEndpoint))
            .WithSummary("List catalog templates (paginated)")
            .WithDescription("Browse curated visual email templates with optional category filtering.");
    }

    private static async Task<Ok<PaginatedResult<CatalogTemplateResponse>>> HandleAsync(
        PaginationRequest pagination,
        string? category,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var query = new ListCatalogTemplatesQuery(pagination.Page, pagination.PageSize, category);
        var result = await sender.Send(query, cancellationToken);
        return TypedResults.Ok(result);
    }
}
