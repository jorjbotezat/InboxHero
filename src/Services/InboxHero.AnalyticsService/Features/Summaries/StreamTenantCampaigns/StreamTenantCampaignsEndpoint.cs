namespace InboxHero.AnalyticsService.Features.Summaries.StreamTenantCampaigns;

public sealed class StreamTenantCampaignsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/analytics/campaigns/stream",
            (
                ICampaignMetricsBroadcaster broadcaster,
                ITenantContext tenantContext,
                CancellationToken cancellationToken) =>
                Handle(broadcaster, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresAnalystOrTenantOwner)
            .WithTags("Analytics")
            .WithName(nameof(StreamTenantCampaignsEndpoint))
            .WithSummary("Stream tenant campaigns live status")
            .WithDescription("Server-Sent Events endpoint streaming real-time status and sending progress for any active campaign in the tenant.");
    }

    private static Microsoft.AspNetCore.Http.HttpResults.ServerSentEventsResult<CampaignLiveMetricsResponse> Handle(
        ICampaignMetricsBroadcaster broadcaster,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        return TypedResults.ServerSentEvents(
            broadcaster.SubscribeTenantAsync(tenantContext.TenantId, cancellationToken),
            eventType: "campaign-metrics");
    }
}
