using InboxHero.Shared.Exports;

namespace InboxHero.ContactManagementApi.Features.Contacts.Export.Stream;

public sealed class StreamContactsExportEndpoint : IEndpoint
{
    public const string EventType = ExportEndpointHelpers.ProgressEventType;

    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/contacts/exports/{jobId:guid}/stream",
                (
                    Guid jobId,
                    IExportJobCoordinator coordinator,
                    ITenantContext tenantContext,
                    CancellationToken cancellationToken) =>
                    Handle(jobId, coordinator, tenantContext.TenantId, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
            .WithTags(nameof(Contact))
            .WithName(nameof(StreamContactsExportEndpoint))
            .WithSummary("Stream contact CSV export progress in real-time")
            .WithDescription("Server-Sent Events endpoint streaming ExportJobSnapshot updates until the export completes, fails, or expires.");
    }

    internal static ServerSentEventsResult<ExportJobSnapshot> Handle(
        Guid jobId,
        IExportJobCoordinator coordinator,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        return TypedResults.ServerSentEvents(
            StreamAsync(jobId, coordinator, tenantId, cancellationToken),
            eventType: EventType);
    }

    internal static IAsyncEnumerable<ExportJobSnapshot> StreamAsync(
        Guid jobId,
        IExportJobCoordinator coordinator,
        Guid tenantId,
        CancellationToken cancellationToken) =>
        ExportEndpointHelpers.StreamSnapshotsAsync(coordinator, tenantId, jobId, cancellationToken);
}
