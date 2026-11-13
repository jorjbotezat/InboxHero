using System.Runtime.CompilerServices;
using InboxHero.AnalyticsService.Features.Summaries;

namespace InboxHero.AnalyticsService.Features.Summaries.StreamCampaignMetrics;

public sealed class StreamCampaignMetricsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/analytics/campaigns/{campaignId:guid}/stream",
            (
                Guid campaignId,
                ICampaignMetricsBroadcaster broadcaster,
                ITenantContext tenantContext,
                CancellationToken cancellationToken) =>
                Handle(campaignId, broadcaster, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresAnalystOrTenantOwner)
            .WithTags("Analytics")
            .WithName(nameof(StreamCampaignMetricsEndpoint))
            .WithSummary("Stream campaign metrics in real-time")
            .WithDescription("Server-Sent Events endpoint streaming real-time send/open/click metrics for an active campaign.");
    }

    private static IResult Handle(
        Guid campaignId,
        ICampaignMetricsBroadcaster broadcaster,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        return TypedResults.ServerSentEvents(
            StreamAsync(campaignId, broadcaster, tenantContext.TenantId, cancellationToken),
            eventType: "campaign-metrics");
    }

    private static async IAsyncEnumerable<CampaignLiveMetricsResponse> StreamAsync(
        Guid campaignId,
        ICampaignMetricsBroadcaster broadcaster,
        Guid tenantId,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // 1. Subscribe FIRST so no live ticks are missed during snapshot generation
        var updates = broadcaster.SubscribeCampaignAsync(tenantId, campaignId, cancellationToken);

        // 2. Initial snapshot
        var initial = await broadcaster.GetSnapshotAsync(tenantId, campaignId, cancellationToken);
        if (initial is not null)
        {
            yield return initial;
        }

        // 3. Stream coalesced updates
        await foreach (var update in updates)
        {
            yield return update;
        }
    }
}
