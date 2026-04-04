using InboxHero.Shared.Auth;

namespace InboxHero.SegmentationService.Features.Segments.Get;

public sealed class GetSegmentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/segments/{segmentId:guid}",
                async (Guid segmentId, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(segmentId, sender, tenantContext, cancellationToken)
            )
            .Produces<Segment>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .WithTags(nameof(Segment))
            .WithName(nameof(GetSegmentEndpoint))
            .WithSummary("Get segment by ID")
            .WithDescription("Retrieve a segment by its ID")
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner);
    }

    private async Task<Ok<Segment>> HandleAsync(Guid segmentId, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken)
    {
        var getSegmentQuery = new GetSegmentQuery(
            tenantId: tenantContext.TenantId,
            SegmentId: segmentId
        );

        var segment = await sender.Send(getSegmentQuery, cancellationToken);

        return TypedResults.Ok(segment);
    }
}
