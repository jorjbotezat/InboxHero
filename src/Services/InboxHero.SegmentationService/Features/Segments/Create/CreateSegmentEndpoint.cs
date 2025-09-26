using InboxHero.SegmentationService.Features.Segments.Get;

namespace InboxHero.SegmentationService.Features.Segments.Create;

public class CreateSegmentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost(
                "/segments",
                async (CreateSegmentCommand command, ISender sender, LinkGenerator linker, CancellationToken cancellationToken) =>
                    await HandleAsync(command, sender, linker, cancellationToken)
            )
            .Produces<Segment>(StatusCodes.Status201Created)
            .WithTags(nameof(Segment))
            .WithName(nameof(CreateSegmentCommand))
            .WithSummary("Create segment")
            .WithDescription("Create a new segment");
    }

    public async Task<Created<Segment>> HandleAsync(
        CreateSegmentCommand command,
        ISender sender,
        LinkGenerator linker,
        CancellationToken cancellationToken
    )
    {
        command = command with
        {
            TenantId = Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af")
        };
        var result = await sender.Send(command, cancellationToken);

        var path = linker.GetPathByName(nameof(GetSegmentEndpoint), new { id = result.Id });

        return TypedResults.Created(path, result);
    }
}
