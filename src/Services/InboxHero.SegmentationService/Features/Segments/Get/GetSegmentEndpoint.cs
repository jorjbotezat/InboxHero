

namespace InboxHero.SegmentationService.Features.Segments.Get;

public sealed class GetSegmentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/segments/{segmentId:guid}",
                async (Guid segmentId, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(segmentId, sender, cancellationToken)
            )
            .Produces<Segment>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .WithTags(nameof(Segment))
            .WithName(nameof(GetSegmentEndpoint))
            .WithSummary("Get segment by ID")
            .WithDescription("Retrieve a segment by its ID");
    }

    private async Task<Ok<Segment>> HandleAsync(Guid segmentId, ISender sender, CancellationToken cancellationToken)
    {
        var getSegmentQuery = new GetSegmentQuery(
            tenantId: Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af"),
            SegmentId: segmentId
        );

        var segment = await sender.Send(getSegmentQuery, cancellationToken);

        return TypedResults.Ok(segment);
    }
}
