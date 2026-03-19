namespace InboxHero.EmailTemplateService.Features.Templates.Images;

public sealed class DeleteTemplateImageEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapDelete("/templates/images/{imageId:guid}", async (
            Guid imageId,
            ISender sender,
            CancellationToken ct) =>
        {
            var command = new DeleteTemplateImageCommand(imageId);
            await sender.Send(command, ct);
            return Results.NoContent();
        })
        .RequireAuthorization()
        .WithTags("Templates")
        .WithName(nameof(DeleteTemplateImageEndpoint))
        .WithSummary("Delete a tenant image")
        .WithDescription("Deletes an image from Azure Blob Storage by its ID");
    }
}
