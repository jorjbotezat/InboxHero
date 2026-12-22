namespace InboxHero.JourneyService.Features.Journeys.Pause;

public sealed class PauseJourneyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/journeys/{id:guid}/pause", HandleAsync)
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<JourneyResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound)
            .WithTags("Journeys")
            .WithName(nameof(PauseJourneyEndpoint))
            .WithSummary("Pause an active journey");

    private static async Task<Ok<JourneyResponse>> HandleAsync(
        Guid id,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var journey = await sender.Send(new PauseJourneyCommand(tenantContext.TenantId, id), cancellationToken);
        return TypedResults.Ok(JourneyResponse.FromEntity(journey));
    }
}
