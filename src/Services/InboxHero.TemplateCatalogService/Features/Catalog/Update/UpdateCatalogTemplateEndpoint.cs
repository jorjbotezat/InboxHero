using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace InboxHero.TemplateCatalogService.Features.Catalog.Update;

public sealed class UpdateCatalogTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPatch(
                "/catalog/templates/{templateId:guid}",
                async (Guid templateId, UpdateCatalogTemplateRequest request, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(templateId, request, sender, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresPlatformAdmin)
            .Produces<CatalogTemplateResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Catalog")
            .WithName(nameof(UpdateCatalogTemplateEndpoint))
            .WithSummary("Update catalog template metadata")
            .WithDescription("Updates the name, category, subject, or description of a catalog template (PlatformAdmin only).");
    }

    private static async Task<Ok<CatalogTemplateResponse>> HandleAsync(
        Guid templateId,
        UpdateCatalogTemplateRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var command = new UpdateCatalogTemplateCommand(
            templateId,
            request.Name,
            request.Category,
            request.Subject,
            request.Description);

        var result = await sender.Send(command, cancellationToken);
        return TypedResults.Ok(result);
    }
}
