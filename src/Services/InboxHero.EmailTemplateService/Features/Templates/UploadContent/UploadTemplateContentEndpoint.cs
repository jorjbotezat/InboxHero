using MediatR;

namespace InboxHero.EmailTemplateService.Features.Templates.UploadContent;

public sealed class UploadTemplateContentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut("/templates/{templateId:guid}/content",
                async (Guid templateId, UploadContentRequest request, ISender sender, CancellationToken cancellationToken) =>
                {
                    var command = new UploadTemplateContentCommand(
                        request.TenantId,
                        templateId,
                        request.Html,
                        request.BeeFreeJson);

                    await sender.Send(command, cancellationToken);

                    return TypedResults.NoContent();
                })
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status400BadRequest)
            .WithTags("Templates")
            .WithName(nameof(UploadTemplateContentEndpoint))
            .WithSummary("Upload or update template content")
            .WithDescription("Uploads HTML and optional BeeFree JSON content to Azure Blob Storage");
    }
}

public sealed record UploadContentRequest(
    Guid TenantId,
    string Html,
    string? BeeFreeJson = null);
