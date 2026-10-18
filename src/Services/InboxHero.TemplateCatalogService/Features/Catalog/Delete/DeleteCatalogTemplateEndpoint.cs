using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace InboxHero.TemplateCatalogService.Features.Catalog.Delete;

public sealed class DeleteCatalogTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapDelete(
                "/catalog/templates/{templateId:guid}",
                async (Guid templateId, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(templateId, sender, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresPlatformAdmin)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Catalog")
            .WithName(nameof(DeleteCatalogTemplateEndpoint))
            .WithSummary("Delete a catalog template")
            .WithDescription("Permanently removes a catalog template record and its blob assets from the platform (PlatformAdmin only).");
    }

    private static async Task<NoContent> HandleAsync(
        Guid templateId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var command = new DeleteCatalogTemplateCommand(templateId);
        await sender.Send(command, cancellationToken);
        return TypedResults.NoContent();
    }
}
