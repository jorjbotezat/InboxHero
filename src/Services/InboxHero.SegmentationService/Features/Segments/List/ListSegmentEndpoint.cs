namespace InboxHero.SegmentationService.Features.Segments.List;

public sealed class ListSegmentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/segments",
                async (int? page, int? pageSize, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(page, pageSize, sender, cancellationToken)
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
        CancellationToken cancellationToken)
    {
        var p = page is null or < 1 ? 1 : page.Value;
        var ps = pageSize is null or < 1 ? 50 : Math.Min(pageSize.Value, 500);

        var query = new ListSegmentQuery(
            TenantId: Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af"),
            Page: p,
            PageSize: ps);

        var result = await sender.Send(query, cancellationToken);
        return TypedResults.Ok(result);
    }
}
