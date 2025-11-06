namespace InboxHero.EmailTemplateService.Features.Templates.Update;

public sealed class UpdateTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPatch("/templates/{templateId:guid}",
                async (Guid templateId, UpdateTemplateRequest request, ISender sender, CancellationToken cancellationToken) =>
                {
                    var command = new UpdateTemplateCommand(
                        request.TenantId,
                        templateId,
                        request.Name,
                        request.Subject,
                        request.Description);

                    await sender.Send(command, cancellationToken);

                    return TypedResults.NoContent();
                })
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .WithTags("Templates")
            .WithName(nameof(UpdateTemplateEndpoint))
            .WithSummary("Update template metadata")
            .WithDescription("Updates template name, subject, and description");
    }
}

public sealed record UpdateTemplateRequest(
    Guid TenantId,
    string Name,
    string? Subject = null,
    string? Description = null);
