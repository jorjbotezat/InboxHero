using InboxHero.EmailTemplateService.Features.Templates.Create;
using InboxHero.Shared.Kernel.Results;

namespace InboxHero.EmailTemplateService.Features.Templates.List;

public sealed class ListTemplatesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/templates",
                async (Guid tenantId, int? page, int? pageSize, bool? draftsOnly, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(tenantId, page, pageSize, draftsOnly, sender, cancellationToken)
            )
            .Produces<PaginatedResult<TemplateResponse>>(StatusCodes.Status200OK)
            .WithTags("Templates")
            .WithName(nameof(ListTemplatesEndpoint))
            .WithSummary("List templates (paginated)")
            .WithDescription("List paginated templates for a tenant");
    }

    private async Task<Ok<PaginatedResult<TemplateResponse>>> HandleAsync(
        Guid tenantId,
        int? page,
        int? pageSize,
        bool? draftsOnly,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var p = (page is null or < 1) ? 1 : page.Value;
        var ps = (pageSize is null or < 1) ? 50 : Math.Min(pageSize.Value, 500);

        var query = new ListTemplatesQuery(tenantId, p, ps, draftsOnly ?? false);
        var result = await sender.Send(query, cancellationToken);

        var responseResult = new PaginatedResult<TemplateResponse>(
            result.Items.Select(t => new TemplateResponse(t)).ToList(),
            result.Page,
            result.PageSize,
            result.TotalCount);

        return TypedResults.Ok(responseResult);
    }
}
