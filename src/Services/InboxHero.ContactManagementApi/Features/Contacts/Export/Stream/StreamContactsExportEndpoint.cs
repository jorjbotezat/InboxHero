using System.Runtime.CompilerServices;

using InboxHero.Shared.Exports;

namespace InboxHero.ContactManagementApi.Features.Contacts.Export.Stream;

public sealed class StreamContactsExportEndpoint : IEndpoint
{
    public const string EventType = "export-progress";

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

    internal static async IAsyncEnumerable<ExportJobSnapshot> StreamAsync(
        Guid jobId,
        IExportJobCoordinator coordinator,
        Guid tenantId,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var updates = coordinator.SubscribeAsync(tenantId, jobId, cancellationToken);
        await using var enumerator = updates.GetAsyncEnumerator(cancellationToken);

        while (await TryMoveNextAsync(enumerator, cancellationToken))
        {
            yield return enumerator.Current;
        }
    }

    private static async Task<bool> TryMoveNextAsync(
        IAsyncEnumerator<ExportJobSnapshot> enumerator,
        CancellationToken cancellationToken)
    {
        try
        {
            return await enumerator.MoveNextAsync();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
