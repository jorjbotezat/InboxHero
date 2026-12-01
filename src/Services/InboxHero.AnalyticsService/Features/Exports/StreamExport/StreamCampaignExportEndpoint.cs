namespace InboxHero.AnalyticsService.Features.Exports.StreamExport;

public sealed class StreamCampaignExportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/analytics/exports/{jobId:guid}/stream",
            (
                Guid jobId,
                IExportJobCoordinator coordinator,
                ITenantContext tenantContext,
                CancellationToken cancellationToken) =>
                Handle(jobId, coordinator, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresAnalystOrTenantOwner)
            .WithTags("Analytics Exports")
            .WithName(nameof(StreamCampaignExportEndpoint))
            .WithSummary("Stream campaign export job progress")
            .WithDescription("Server-Sent Events endpoint streaming ExportJobSnapshot progress updates until the export completes or fails.");
    }

    internal static IResult Handle(
        Guid jobId,
        IExportJobCoordinator coordinator,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        return TypedResults.ServerSentEvents(
            ExportEndpointHelpers.StreamSnapshotsAsync(coordinator, tenantContext.TenantId, jobId, cancellationToken),
            eventType: ExportEndpointHelpers.ProgressEventType);
    }
}
