namespace InboxHero.TemplateCatalogService.Features.Catalog.UploadContent;

public sealed class UploadCatalogTemplateContentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut(
                "/catalog/templates/{templateId:guid}/content",
                async (Guid templateId, UploadCatalogTemplateContentRequest request, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(templateId, request, sender, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresPlatformAdmin)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Catalog")
            .WithName(nameof(UploadCatalogTemplateContentEndpoint))
            .WithSummary("Upload or update catalog template content")
            .WithDescription("Uploads HTML and Unlayer design JSON content to Azure Blob Storage (PlatformAdmin only).");
    }

    private static async Task<NoContent> HandleAsync(
        Guid templateId,
        UploadCatalogTemplateContentRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var command = new UploadCatalogTemplateContentCommand(
            templateId,
            request.Html,
            request.DesignJson);

        await sender.Send(command, cancellationToken);
        return TypedResults.NoContent();
    }
}

public sealed record UploadCatalogTemplateContentRequest(
    [Required(ErrorMessage = "HTML content is required")]
    [ValidHtml]
    string Html,
    [ValidJson]
    string? DesignJson = null);
