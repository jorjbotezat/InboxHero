using InboxHero.Shared.Auth;

namespace InboxHero.EmailTemplateService.Features.Templates.Publish;

public sealed class PublishTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost(
                "/templates/{templateId:guid}/publish",
                async ([Description("The unique identifier of the template to be published.")] Guid templateId, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(templateId, sender, tenantContext, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresTemplateDesigner)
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
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var command = new PublishTemplateCommand(tenantContext.TenantId, templateId);
        await sender.Send(command, cancellationToken);

        return TypedResults.NoContent();
    }
}
