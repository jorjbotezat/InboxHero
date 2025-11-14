namespace InboxHero.SegmentationService.Features.Segments.Update;

public sealed class UpdateSegmentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut(
                "/segments/{id:guid}",
                async (Guid id, UpdateSegmentRequest request, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(id, request, sender, cancellationToken)
            )
            .Produces<Segment>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags(nameof(Segment))
            .WithName(nameof(UpdateSegmentEndpoint))
            .WithSummary("Update segment")
            .WithDescription("Update an existing segment");
    }

    private async Task<Ok<Segment>> HandleAsync(
        Guid id,
        UpdateSegmentRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var command = new UpdateSegmentCommand(
            TenantId: Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af"),
            SegmentId: id,
            Name: request.Name,
            Criteria: request.Criteria
        );

        var updatedSegment = await sender.Send(command, cancellationToken);

        return TypedResults.Ok(updatedSegment);
    }
}

public sealed record UpdateSegmentRequest(
    [Required(ErrorMessage = "Segment name is required")]
    [MinLength(1, ErrorMessage = "Segment name cannot be empty")]
    [MaxLength(200, ErrorMessage = "Segment name cannot exceed 200 characters")]
    string Name,
    [Required(ErrorMessage = "Criteria is required")]
    [ValidCriteria]
    Criteria Criteria
);
