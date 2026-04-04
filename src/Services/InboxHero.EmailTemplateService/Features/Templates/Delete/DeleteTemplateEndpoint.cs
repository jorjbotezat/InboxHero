using InboxHero.Shared.Auth;
using System.ComponentModel;

namespace InboxHero.EmailTemplateService.Features.Templates.Delete;

public sealed class DeleteTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapDelete(
                "/templates/{templateId:guid}",
                async ([Description("The unique identifier of the template to be deleted.")] Guid templateId, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(templateId, sender, tenantContext, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresTemplateDesigner)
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
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var command = new DeleteTemplateCommand(tenantContext.TenantId, templateId);
        await sender.Send(command, cancellationToken);

        return TypedResults.NoContent();
    }
}
