namespace InboxHero.EmailTemplateService.Features.Templates.UploadContent;

public sealed class UploadTemplateContentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut(
                "/templates/{templateId:guid}/content",
                async (Guid templateId, UploadContentRequest request, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(templateId, request, sender, cancellationToken)
            )
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status400BadRequest)
            .WithTags("Templates")
            .WithName(nameof(UploadTemplateContentEndpoint))
            .WithSummary("Upload or update template content")
            .WithDescription("Uploads HTML and optional BeeFree JSON content to Azure Blob Storage");
    }

    private async Task<NoContent> HandleAsync(
        Guid templateId,
        UploadContentRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var command = new UploadTemplateContentCommand(
            Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af"),
            templateId,
            request.Html,
            request.BeeFreeJson);

        await sender.Send(command, cancellationToken);

        return TypedResults.NoContent();
    }
}

public sealed record UploadContentRequest(
    [Required(ErrorMessage = "HTML content is required")]
    [MinLength(1, ErrorMessage = "HTML content cannot be empty")]
    string Html,
    string? BeeFreeJson = null);
