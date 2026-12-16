namespace InboxHero.SegmentationService.Features.Segments.Create;

public class CreateSegmentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost(
                "/segments",
                async (CreateSegmentRequest request, ISender sender, ITenantContext tenantContext, LinkGenerator linker, CancellationToken cancellationToken) =>
                    await HandleAsync(request, sender, tenantContext, linker, cancellationToken)
            )
            .Produces<CreateSegmentResponse>(StatusCodes.Status201Created)
            .WithTags(nameof(Segment))
            .WithName(nameof(CreateSegmentCommand))
            .WithSummary("Create segment")
            .WithDescription("Create a new segment")
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner);
    }

    public async Task<Created<CreateSegmentResponse>> HandleAsync(
        CreateSegmentRequest request,
        ISender sender,
        ITenantContext tenantContext,
        LinkGenerator linker,
        CancellationToken cancellationToken
    )
    {
        var command = new CreateSegmentCommand(
            TenantId: tenantContext.TenantId,
            Name: request.Name,
            Criteria: request.Criteria,
            SourcePrompt: request.SourcePrompt
        );

        var result = await sender.Send(command, cancellationToken);

        var path = linker.GetPathByName(nameof(GetSegmentEndpoint), new { id = result.Id });

        return TypedResults.Created(path, result);
    }
}

public sealed record CreateSegmentRequest(
    [Required(ErrorMessage = "Segment name is required")]
    [MinLength(1, ErrorMessage = "Segment name cannot be empty")]
    [MaxLength(200, ErrorMessage = "Segment name cannot exceed 200 characters")]
    string Name,
    [Required(ErrorMessage = "Criteria is required")]
    [ValidCriteria]
    Criteria Criteria,
    [MaxLength(1000, ErrorMessage = "Source prompt cannot exceed 1000 characters")]
    string? SourcePrompt = null
);

public sealed record CreateSegmentResponse(
    Guid Id,
    Guid TenantId,
    string Name,
    Criteria Criteria,
    long ContactCount,
    DateTime? ContactCountUpdatedAt,
    DateTime CreatedAt,
    DateTime? LastModifiedAt)
{
    public CreateSegmentResponse(Segment segment) : this(
        segment.Id,
        segment.TenantId,
        segment.Name,
        segment.Criteria,
        segment.ContactCount,
        segment.ContactCountUpdatedAt,
        segment.CreatedAt,
        segment.LastModifiedAt)
    { }
}
