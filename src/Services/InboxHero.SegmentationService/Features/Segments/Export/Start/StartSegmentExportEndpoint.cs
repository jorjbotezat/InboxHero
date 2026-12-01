namespace InboxHero.SegmentationService.Features.Segments.Export.Start;

public sealed record StartSegmentExportResponse(Guid JobId);

public sealed class StartSegmentExportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost(
                "/segments/{segmentId:guid}/export/csv",
                async (
                    Guid segmentId,
                    ISender sender,
                    ITenantContext tenantContext,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(segmentId, sender, tenantContext, cancellationToken))
            .Produces<StartSegmentExportResponse>(StatusCodes.Status202Accepted)
            .Produces(StatusCodes.Status404NotFound)
            .WithTags(nameof(Segment))
            .WithName(nameof(StartSegmentExportEndpoint))
            .WithSummary("Start asynchronous segment CSV export")
            .WithDescription("Creates an asynchronous CSV export job for the contacts matching a segment.")
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner);
    }

    internal static async Task<Accepted<StartSegmentExportResponse>> HandleAsync(
        Guid segmentId,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var command = new StartSegmentExportCommand(tenantContext.TenantId, segmentId);
        var response = await sender.Send(command, cancellationToken);

        return TypedResults.Accepted($"/api/segments/exports/{response.JobId}/stream", response);
    }
}
