namespace InboxHero.JourneyService.Features.Journeys.Get;

public sealed class GetJourneyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/journeys/{id:guid}", HandleAsync)
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<JourneyResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .WithTags("Journeys")
            .WithName(nameof(GetJourneyEndpoint))
            .WithSummary("Get journey by ID");

    private static async Task<Ok<JourneyResponse>> HandleAsync(
        Guid id,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var journey = await sender.Send(new GetJourneyQuery(tenantContext.TenantId, id), cancellationToken);
        return TypedResults.Ok(JourneyResponse.FromEntity(journey));
    }
}
