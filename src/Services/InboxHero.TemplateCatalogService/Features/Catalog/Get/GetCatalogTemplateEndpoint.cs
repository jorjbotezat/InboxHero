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

public sealed record CatalogTemplateResponse(
    Guid Id,
    string Slug,
    string Name,
    string Category,
    string? Subject,
    string? Description,
    string HtmlBlobPath,
    string DesignJsonBlobPath,
    bool HasContent,
    bool IsActive,
    DateTime CreatedAt,
    DateTime? LastModifiedAt)
{
    public CatalogTemplateResponse(CatalogTemplate template) : this(
        template.Id,
        template.Slug,
        template.Name,
        template.Category,
        template.Subject,
        template.Description,
        template.HtmlBlobPath,
        template.DesignJsonBlobPath,
        template.HasContent,
        template.IsActive,
        template.CreatedAt,
        template.LastModifiedAt)
    { }
}
