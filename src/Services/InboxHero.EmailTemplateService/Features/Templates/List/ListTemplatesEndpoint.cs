using InboxHero.Shared.Auth;

namespace InboxHero.EmailTemplateService.Features.Templates.List;

public sealed class ListTemplatesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/templates",
                async ([AsParameters] PaginationRequest pagination, bool? draftsOnly, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(pagination, draftsOnly, sender, tenantContext, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresTemplateDesigner)
            .Produces<PaginatedResult<TemplateResponse>>(StatusCodes.Status200OK)
            .WithTags("Templates")
            .WithName(nameof(ListTemplatesEndpoint))
            .WithSummary("List templates (paginated)")
            .WithDescription("List paginated templates for a tenant");
    }

    private async Task<Ok<PaginatedResult<TemplateResponse>>> HandleAsync(
        PaginationRequest pagination,
        bool? draftsOnly,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var query = new ListTemplatesQuery(tenantContext.TenantId, pagination.Page, pagination.PageSize, draftsOnly ?? false);
        var result = await sender.Send(query, cancellationToken);

        var responseResult = PaginatedResult<TemplateResponse>.Create(
            result.Items.Select(t => new TemplateResponse(t)),
            result.Page,
            result.PageSize,
            result.TotalCount);

        return TypedResults.Ok(responseResult);
    }
}
