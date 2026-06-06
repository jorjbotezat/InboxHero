namespace InboxHero.CampaignService.Features.Journeys.Get;

public sealed class GetJourneyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/journeys/{id:guid}",
            async (Guid id, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                await HandleAsync(id, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignView)
            .Produces<JourneyResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Journeys")
            .WithName(nameof(GetJourneyEndpoint))
            .WithSummary("Get journey")
            .WithDescription("Retrieves a single journey by id.");
    }

    private static async Task<Ok<JourneyResponse>> HandleAsync(
        Guid id,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var journey = await sender.Send(new GetJourneyQuery(id, tenantContext.TenantId), cancellationToken);
        return TypedResults.Ok(JourneyResponse.FromEntity(journey));
    }
}
