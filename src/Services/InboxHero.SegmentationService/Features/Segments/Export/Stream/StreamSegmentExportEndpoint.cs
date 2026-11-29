using System.Runtime.CompilerServices;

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
            eventType: "export-progress");
    }

    internal static async IAsyncEnumerable<ExportJobSnapshot> StreamSnapshotsAsync(
        IExportJobCoordinator coordinator,
        Guid tenantId,
        Guid jobId,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var enumerator = coordinator.SubscribeAsync(tenantId, jobId, cancellationToken)
            .GetAsyncEnumerator(cancellationToken);
        try
        {
            while (true)
            {
                ExportJobSnapshot item;
                try
                {
                    if (!await enumerator.MoveNextAsync())
                    {
                        break;
                    }

                    item = enumerator.Current;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                yield return item;
            }
        }
        finally
        {
            await enumerator.DisposeAsync();
        }
    }
}
