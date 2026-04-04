using InboxHero.Shared.Auth;

namespace InboxHero.SegmentationService.Features.Segments.Update;

public sealed class UpdateSegmentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut(
                "/segments/{id:guid}",
                async (Guid id, UpdateSegmentRequest request, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(id, request, sender, tenantContext, cancellationToken)
            )
            .Produces<Segment>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags(nameof(Segment))
            .WithName(nameof(UpdateSegmentEndpoint))
            .WithSummary("Update segment")
            .WithDescription("Update an existing segment")
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner);
    }

    private async Task<Ok<Segment>> HandleAsync(
        Guid id,
        UpdateSegmentRequest request,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var command = new UpdateSegmentCommand(
            TenantId: tenantContext.TenantId,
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
