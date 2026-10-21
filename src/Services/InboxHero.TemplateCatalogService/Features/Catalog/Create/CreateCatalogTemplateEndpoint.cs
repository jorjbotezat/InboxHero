using InboxHero.TemplateCatalogService.Features.Catalog.Get;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace InboxHero.TemplateCatalogService.Features.Catalog.Create;

public sealed class CreateCatalogTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost(
                "/catalog/templates",
                async (CreateCatalogTemplateRequest request, ISender sender, LinkGenerator linker, CancellationToken cancellationToken) =>
                    await HandleAsync(request, sender, linker, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresPlatformAdmin)
            .Produces<CatalogTemplateResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithTags("Catalog")
            .WithName(nameof(CreateCatalogTemplateEndpoint))
            .WithSummary("Create a new catalog template")
            .WithDescription("Creates a new catalog template metadata record (PlatformAdmin only). Content can then be uploaded via PUT /catalog/templates/{id}/content.");
    }

    private static async Task<Created<CatalogTemplateResponse>> HandleAsync(
        CreateCatalogTemplateRequest request,
        ISender sender,
        LinkGenerator linker,
        CancellationToken cancellationToken)
    {
        var command = new CreateCatalogTemplateCommand(
            request.Slug,
            request.Name,
            request.Category,
            request.Subject,
            request.Description);

        var template = await sender.Send(command, cancellationToken);

        var path = linker.GetPathByName(nameof(GetCatalogTemplateEndpoint), new { templateId = template.Id })
                   ?? $"/api/catalog/templates/{template.Id}";

        return TypedResults.Created(path, template);
    }
}
