namespace InboxHero.SegmentationService.Features.Segments.Export.Stream;

public sealed class StreamSegmentExportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/segments/exports/{jobId:guid}/stream",
                (
                    Guid jobId,
                    IExportJobCoordinator coordinator,
                    ITenantContext tenantContext,
                    CancellationToken cancellationToken) =>
                    Handle(jobId, coordinator, tenantContext, cancellationToken))
            .Produces<ExportJobSnapshot>(StatusCodes.Status200OK, "text/event-stream")
            .Produces(StatusCodes.Status404NotFound)
            .WithTags(nameof(Segment))
            .WithName(nameof(StreamSegmentExportEndpoint))
            .WithSummary("Stream segment export progress")
            .WithDescription("Server-Sent Events endpoint streaming real-time ExportJobSnapshot updates for a segment CSV export.")
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner);
    }

    internal static IResult Handle(
        Guid jobId,
        IExportJobCoordinator coordinator,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var snapshot = coordinator.GetSnapshot(tenantContext.TenantId, jobId);
        if (snapshot is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.ServerSentEvents(
            StreamSnapshotsAsync(coordinator, tenantContext.TenantId, jobId, cancellationToken),
            eventType: ExportEndpointHelpers.ProgressEventType);
    }

    internal static IAsyncEnumerable<ExportJobSnapshot> StreamSnapshotsAsync(
        IExportJobCoordinator coordinator,
        Guid tenantId,
        Guid jobId,
        CancellationToken cancellationToken) =>
        ExportEndpointHelpers.StreamSnapshotsAsync(coordinator, tenantId, jobId, cancellationToken);
}
