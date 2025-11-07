using System.ComponentModel;

namespace InboxHero.EmailTemplateService.Features.Templates.Publish;

public sealed class PublishTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost(
                "/templates/{templateId:guid}/publish",
                async ([Description("The unique identifier of the template to be published.")] Guid templateId, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(templateId, sender, cancellationToken)
            )
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Templates")
            .WithName(nameof(PublishTemplateEndpoint))
            .WithSummary("Publish template")
            .WithDescription("Publish a template (change from draft to published)");
    }

    private async Task<NoContent> HandleAsync(
        Guid templateId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var command = new PublishTemplateCommand(Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af"), templateId);
        await sender.Send(command, cancellationToken);

        return TypedResults.NoContent();
    }
}
