namespace InboxHero.JourneyService.Features.Journeys.StreamMetrics;

public sealed class StreamJourneyMetricsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/journeys/{id:guid}/metrics/stream", HandleAsync)
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .WithTags("Journeys")
            .WithName(nameof(StreamJourneyMetricsEndpoint))
            .WithSummary("Stream real-time journey per-node metrics via SSE");

    private static async Task<ServerSentEventsResult<JourneyMetricsSnapshot>> HandleAsync(
        Guid id,
        IJourneyMetricsSnapshotBuilder snapshotBuilder,
        IJourneyMetricsBroadcaster broadcaster,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId;
        var initialSnapshot = await snapshotBuilder.BuildAsync(tenantId, id, cancellationToken);

        return TypedResults.ServerSentEvents(
            StreamUpdatesAsync(tenantId, id, initialSnapshot, broadcaster, cancellationToken),
            eventType: "journey-metrics");
    }

    private static async IAsyncEnumerable<JourneyMetricsSnapshot> StreamUpdatesAsync(
        Guid tenantId,
        Guid journeyId,
        JourneyMetricsSnapshot initialSnapshot,
        IJourneyMetricsBroadcaster broadcaster,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        yield return initialSnapshot;

        await foreach (var snapshot in broadcaster.SubscribeAsync(tenantId, journeyId, cancellationToken))
        {
            yield return snapshot;
        }
    }
}
