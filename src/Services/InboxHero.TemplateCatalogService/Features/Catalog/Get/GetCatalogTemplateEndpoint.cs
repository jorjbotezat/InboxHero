using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace InboxHero.TemplateCatalogService.Features.Catalog.Get;

public sealed class GetCatalogTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/catalog/templates/{templateId:guid}",
                async (Guid templateId, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(templateId, sender, cancellationToken)
            )
            .RequireAuthorization()
            .Produces<CatalogTemplateResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Catalog")
            .WithName(nameof(GetCatalogTemplateEndpoint))
            .WithSummary("Get catalog template by ID")
            .WithDescription("Retrieve catalog template metadata by ID.");
    }

    private static async Task<Ok<CatalogTemplateResponse>> HandleAsync(
        Guid templateId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var query = new GetCatalogTemplateQuery(templateId);
        var result = await sender.Send(query, cancellationToken);
        return TypedResults.Ok(result);
    }
}
