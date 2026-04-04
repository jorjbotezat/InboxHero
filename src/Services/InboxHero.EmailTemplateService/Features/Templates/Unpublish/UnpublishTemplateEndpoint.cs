using InboxHero.Shared.Auth;

namespace InboxHero.EmailTemplateService.Features.Templates.Unpublish;

public sealed class UnpublishTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost(
                "/templates/{templateId:guid}/unpublish",
                async ([Description("The unique identifier of the template to be unpublished.")] Guid templateId, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(templateId, sender, tenantContext, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresTemplateDesigner)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Templates")
            .WithName(nameof(UnpublishTemplateEndpoint))
            .WithSummary("Unpublish template")
            .WithDescription("Unpublish a template (change from published to draft)");
    }

    private async Task<NoContent> HandleAsync(
        Guid templateId,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var command = new UnpublishTemplateCommand(tenantContext.TenantId, templateId);
        await sender.Send(command, cancellationToken);

        return TypedResults.NoContent();
    }
}
