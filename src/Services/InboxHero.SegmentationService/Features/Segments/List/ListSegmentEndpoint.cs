

namespace InboxHero.SegmentationService.Features.Segments.List;

public sealed class ListSegmentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/segments",
                async (ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(sender, cancellationToken)
            )
            .Produces<List<Segment>>(StatusCodes.Status200OK)
            .WithTags(nameof(Segment))
            .WithName(nameof(ListSegmentEndpoint))
            .WithSummary("List segments")
            .WithDescription("Retrieve a list of all segments");
    }

    private async Task<Ok<IReadOnlyCollection<Segment>>> HandleAsync(ISender sender, CancellationToken cancellationToken)
    {
        var listSegmentQuery = new ListSegmentQuery(Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af"));

        var segments = await sender.Send(listSegmentQuery, cancellationToken);

        return TypedResults.Ok(segments);
    }
}
