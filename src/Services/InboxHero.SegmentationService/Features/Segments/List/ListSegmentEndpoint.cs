using InboxHero.Shared.Auth;

namespace InboxHero.SegmentationService.Features.Segments.List;

public sealed class ListSegmentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/segments",
                async ([AsParameters] PaginationRequest pagination, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(pagination, sender, tenantContext, cancellationToken)
            )
            .Produces<PaginatedResult<Segment>>(StatusCodes.Status200OK)
            .WithTags(nameof(Segment))
            .WithName(nameof(ListSegmentEndpoint))
            .WithSummary("List segments (paginated)")
            .WithDescription("Retrieve paginated segments")
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner);
    }

    private async Task<Ok<PaginatedResult<Segment>>> HandleAsync(
        PaginationRequest pagination,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var query = new ListSegmentQuery(
            TenantId: tenantContext.TenantId,
            Page: pagination.Page,
            PageSize: pagination.PageSize);

        var result = await sender.Send(query, cancellationToken);
        return TypedResults.Ok(result);
    }
}
