using System.ComponentModel;

namespace InboxHero.EmailTemplateService.Features.Templates.Delete;

public sealed class DeleteTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapDelete(
                "/templates/{templateId:guid}",
                async ([Description("The unique identifier of the template to be deleted.")] Guid templateId, Guid tenantId, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(templateId, tenantId, sender, cancellationToken)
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
        Guid tenantId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var command = new DeleteTemplateCommand(tenantId, templateId);
        await sender.Send(command, cancellationToken);

        return TypedResults.NoContent();
    }
}
