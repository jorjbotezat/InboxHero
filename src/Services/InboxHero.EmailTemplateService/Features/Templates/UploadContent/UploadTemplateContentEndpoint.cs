using InboxHero.Shared.Auth;

namespace InboxHero.EmailTemplateService.Features.Templates.UploadContent;

public sealed class UploadTemplateContentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut(
                "/templates/{templateId:guid}/content",
                async (Guid templateId, UploadContentRequest request, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(templateId, request, sender, tenantContext, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresTemplateDesigner)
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
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var command = new UploadTemplateContentCommand(
            tenantContext.TenantId,
            templateId,
            request.Html,
            request.DesignJson);

        await sender.Send(command, cancellationToken);

        return TypedResults.NoContent();
    }
}

public sealed record UploadContentRequest(
    [Required(ErrorMessage = "HTML content is required")]
    [ValidHtml]
    string Html,

    [ValidJson]
    string? DesignJson = null);
