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

public sealed record UpdateCatalogTemplateRequest(
    [Required(ErrorMessage = "Name is required")]
    [MaxLength(200, ErrorMessage = "Name cannot exceed 200 characters")]
    string Name,
    [Required(ErrorMessage = "Category is required")]
    [MaxLength(100, ErrorMessage = "Category cannot exceed 100 characters")]
    string Category,
    [MaxLength(500, ErrorMessage = "Subject cannot exceed 500 characters")]
    string? Subject = null,
    [MaxLength(1000, ErrorMessage = "Description cannot exceed 1000 characters")]
    string? Description = null);
