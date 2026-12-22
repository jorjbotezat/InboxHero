namespace InboxHero.JourneyService.Features.Journeys.GetMetrics;

public sealed class GetJourneyMetricsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/journeys/{id:guid}/metrics", HandleAsync)
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<JourneyMetricsSnapshot>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .WithTags("Journeys")
            .WithName(nameof(GetJourneyMetricsEndpoint))
            .WithSummary("Get current per-node and aggregate journey metrics");

    private static async Task<Ok<JourneyMetricsSnapshot>> HandleAsync(
        Guid id,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var snapshot = await sender.Send(new GetJourneyMetricsQuery(tenantContext.TenantId, id), cancellationToken);
        return TypedResults.Ok(snapshot);
    }
}
