namespace InboxHero.EmailTemplateService.Features.Templates.Update;

public sealed class UpdateTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPatch(
                "/templates/{templateId:guid}",
                async (Guid templateId, UpdateTemplateRequest request, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(templateId, request, sender, cancellationToken)
            )
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .WithTags("Templates")
            .WithName(nameof(UpdateTemplateEndpoint))
            .WithSummary("Update template metadata")
            .WithDescription("Updates template name, subject, and description");
    }

    private async Task<NoContent> HandleAsync(
        Guid templateId,
        UpdateTemplateRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var command = new UpdateTemplateCommand(
            Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af"),
            templateId,
            request.Name,
            request.Subject,
            request.Description);

        await sender.Send(command, cancellationToken);

        return TypedResults.NoContent();
    }
}

public sealed record UpdateTemplateRequest(
    string Name,
    string? Subject = null,
    string? Description = null);
