using InboxHero.Shared.Auth;

namespace InboxHero.EmailTemplateService.Features.Images.List;

public sealed class ListImagesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/templates/images", 
            async ([AsParameters] PaginationRequest pagination, ISender sender, CancellationToken ct) =>
                await Handle(pagination, sender, ct))
        .RequireAuthorization(InboxHeroPolicies.RequiresTemplateDesigner)
        .WithTags("Templates")
        .WithName(nameof(ListImagesEndpoint))
        .WithSummary("List tenant images")
        .WithDescription("Returns a paginated list of images uploaded by the tenant");
    }

    private static async Task<IResult> Handle(PaginationRequest pagination, ISender sender, CancellationToken ct)
    {
        var query = new ListImagesQuery(pagination.Page, pagination.PageSize);
        var paged = await sender.Send(query, ct);

        var result = PaginatedResult<ImageInfoResponse>.Create(
            paged.Items.Select(img => new ImageInfoResponse(img.Id, img.Url, img.FileName, img.SizeBytes, img.UploadedAt)),
            paged.Page,
            paged.PageSize,
            paged.TotalCount);

        return Results.Ok(result);
    }
}
