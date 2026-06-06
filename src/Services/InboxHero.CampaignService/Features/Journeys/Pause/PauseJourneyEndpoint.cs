namespace InboxHero.CampaignService.Features.Journeys.Pause;

public sealed class PauseJourneyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/journeys/{id:guid}/pause",
            async (Guid id, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                await HandleAsync(id, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<JourneyResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Journeys")
            .WithName(nameof(PauseJourneyEndpoint))
            .WithSummary("Pause journey")
            .WithDescription("Pauses an active journey.");
    }

    private static async Task<Ok<JourneyResponse>> HandleAsync(
        Guid id,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var journey = await sender.Send(new PauseJourneyCommand(id, tenantContext.TenantId), cancellationToken);
        return TypedResults.Ok(JourneyResponse.FromEntity(journey));
    }
}
