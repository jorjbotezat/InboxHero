using System.ComponentModel;

namespace InboxHero.EmailTemplateService.Features.Templates.Delete;

public sealed class DeleteTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapDelete(
                "/templates/{templateId:guid}",
                async ([Description("The unique identifier of the template to be deleted.")] Guid templateId, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(templateId, sender, cancellationToken)
            )
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Templates")
            .WithName(nameof(DeleteTemplateEndpoint))
            .WithSummary("Delete template")
            .WithDescription("Soft delete a template by ID");
    }

    private async Task<NoContent> HandleAsync(
        Guid templateId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var command = new DeleteTemplateCommand(Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af"), templateId);
        await sender.Send(command, cancellationToken);

        return TypedResults.NoContent();
    }
}
