namespace InboxHero.EmailTemplateService.Features.Templates.List;

public sealed class ListTemplatesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/templates",
                async (int? page, int? pageSize, bool? draftsOnly, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(page, pageSize, draftsOnly, sender, tenantContext, cancellationToken)
            )
            .Produces<PaginatedResult<TemplateResponse>>(StatusCodes.Status200OK)
            .WithTags("Templates")
            .WithName(nameof(ListTemplatesEndpoint))
            .WithSummary("List templates (paginated)")
            .WithDescription("List paginated templates for a tenant");
    }

    private async Task<Ok<PaginatedResult<TemplateResponse>>> HandleAsync(
        int? page,
        int? pageSize,
        bool? draftsOnly,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var p = (page is null or < 1) ? 1 : page.Value;
        var ps = (pageSize is null or < 1) ? 50 : Math.Min(pageSize.Value, 500);

        var query = new ListTemplatesQuery(tenantContext.TenantId, p, ps, draftsOnly ?? false);
        var result = await sender.Send(query, cancellationToken);

        var responseResult = PaginatedResult<TemplateResponse>.Create(
            result.Items.Select(t => new TemplateResponse(t)),
            result.Page,
            result.PageSize,
            result.TotalCount);

        return TypedResults.Ok(responseResult);
    }
}
