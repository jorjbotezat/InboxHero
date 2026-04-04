using InboxHero.Shared.Auth;

namespace InboxHero.EmailTemplateService.Features.Images.Delete;

public sealed class DeleteTemplateImageEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapDelete("/templates/images/{imageId:guid}", async (
            Guid imageId,
            ISender sender,
            CancellationToken ct) =>
            await Handler(imageId, sender, ct))
        .RequireAuthorization(InboxHeroPolicies.RequiresTemplateDesigner)
        .WithTags("Templates")
        .WithName(nameof(DeleteTemplateImageEndpoint))
        .WithSummary("Delete a tenant image")
        .WithDescription("Deletes an image from Azure Blob Storage by its ID");
    }

    private static async Task<IResult> Handler(Guid imageId, ISender sender, CancellationToken ct)
    {
        var command = new DeleteImageCommand(imageId);
        await sender.Send(command, ct);
        return Results.NoContent();
    }
}
