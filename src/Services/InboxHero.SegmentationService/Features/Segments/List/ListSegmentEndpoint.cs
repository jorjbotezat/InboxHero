namespace InboxHero.SegmentationService.Features.Segments.List;

public sealed class ListSegmentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/segments",
                async (int? page, int? pageSize, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(page, pageSize, sender, tenantContext, cancellationToken)
            )
            .Produces<PaginatedResult<Segment>>(StatusCodes.Status200OK)
            .WithTags(nameof(Segment))
            .WithName(nameof(ListSegmentEndpoint))
            .WithSummary("List segments (paginated)")
            .WithDescription("Retrieve paginated segments");
    }

    private async Task<Ok<PaginatedResult<Segment>>> HandleAsync(
        int? page,
        int? pageSize,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var p = page is null or < 1 ? 1 : page.Value;
        var ps = pageSize is null or < 1 ? 50 : Math.Min(pageSize.Value, 500);

        var query = new ListSegmentQuery(
            TenantId: tenantContext.TenantId,
            Page: p,
            PageSize: ps);

        var result = await sender.Send(query, cancellationToken);
        return TypedResults.Ok(result);
    }
}
