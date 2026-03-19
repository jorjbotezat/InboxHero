namespace InboxHero.EmailTemplateService.Features.Templates.Images;

public sealed class ListTemplateImagesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/templates/images", async (
            [AsParameters] PaginationRequest pagination,
            ISender sender,
            CancellationToken ct) =>
        {
            var query = new ListTemplateImagesQuery(pagination.Page, pagination.PageSize);
            var result = await sender.Send(query, ct);
            return Results.Ok(result);
        })
        .RequireAuthorization()
        .WithTags("Templates")
        .WithName(nameof(ListTemplateImagesEndpoint))
        .WithSummary("List tenant images")
        .WithDescription("Returns a paginated list of images uploaded by the tenant");
    }
}
