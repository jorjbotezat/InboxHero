namespace InboxHero.SegmentationService.Features.Segments.Preview;

public sealed class PreviewSegmentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost(
                "/segments/preview",
                async (
                    PreviewSegmentRequest request,
                    ISender sender,
                    ITenantContext tenantContext,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(request, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<PreviewSegmentResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithTags(nameof(Segment))
            .WithName(nameof(PreviewSegmentEndpoint))
            .WithSummary("Preview segment contact count")
            .WithDescription("Returns the count of contacts matching the specified segment criteria without saving a segment.");
    }

    internal static async Task<Ok<PreviewSegmentResponse>> HandleAsync(
        PreviewSegmentRequest request,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var query = new PreviewSegmentQuery(tenantContext.TenantId, request.Criteria);
        var response = await sender.Send(query, cancellationToken);
        return TypedResults.Ok(response);
    }
}

public sealed record PreviewSegmentRequest(
    [Required(ErrorMessage = "Criteria is required")]
    [ValidCriteria]
    Criteria Criteria);

public sealed record PreviewSegmentResponse(long ContactCount);
