

namespace InboxHero.SegmentationService.Features.Segments.Update;

public sealed class UpdateSegmentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut(
                "/segments/{id:guid}",
                async (Guid id, UpdateSegmentCommand command, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(id, command, sender, cancellationToken)
            )
            .Produces<Segment>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags(nameof(Segment))
            .WithName(nameof(UpdateSegmentEndpoint))
            .WithSummary("Update segment")
            .WithDescription("Update an existing segment");
    }

    private async Task<Ok<Segment>> HandleAsync(Guid id, UpdateSegmentCommand command, ISender sender, CancellationToken cancellationToken)
    {
        command = command with
        {
            SegmentId = id,
            TenantId = Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af")
        };

        var updatedSegment = await sender.Send(command, cancellationToken);

        return TypedResults.Ok(updatedSegment);
    }
}
