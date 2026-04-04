using InboxHero.Shared.Auth;

namespace InboxHero.EmailTemplateService.Features.Templates.Get;

public sealed class GetTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/templates/{templateId:guid}",
                async ([Description("The unique identifier of the template to be retrieved.")] Guid templateId, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(templateId, sender, tenantContext, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresTemplateDesigner)
            .Produces<TemplateResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Templates")
            .WithName(nameof(GetTemplateEndpoint))
            .WithSummary("Get template by ID")
            .WithDescription("Retrieve a template by its ID");
    }

    private async Task<Ok<TemplateResponse>> HandleAsync(
        Guid templateId,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var query = new GetTemplateQuery(tenantContext.TenantId, templateId);
        var template = await sender.Send(query, cancellationToken);

        return TypedResults.Ok(new TemplateResponse(template));
    }
}
