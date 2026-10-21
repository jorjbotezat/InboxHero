using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace InboxHero.TemplateCatalogService.Features.Catalog.GetContent;

public sealed class GetCatalogTemplateContentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/catalog/templates/{templateId:guid}/content",
                async (Guid templateId, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(templateId, sender, cancellationToken)
            )
            .RequireAuthorization()
            .Produces<CatalogTemplateContentResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Catalog")
            .WithName(nameof(GetCatalogTemplateContentEndpoint))
            .WithSummary("Get catalog template HTML and Unlayer design JSON")
            .WithDescription("Retrieves the HTML and Unlayer design JSON content for a catalog template from blob storage.");
    }

    private static async Task<Ok<CatalogTemplateContentResponse>> HandleAsync(
        Guid templateId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var query = new GetCatalogTemplateContentQuery(templateId);
        var result = await sender.Send(query, cancellationToken);
        return TypedResults.Ok(result);
    }
}
