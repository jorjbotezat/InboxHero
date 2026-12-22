namespace InboxHero.JourneyService.Features.Journeys.Stop;

public sealed class StopJourneyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/journeys/{id:guid}/stop", HandleAsync)
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<JourneyResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .WithTags("Journeys")
            .WithName(nameof(StopJourneyEndpoint))
            .WithSummary("Stop a journey and exit all active enrollments");

    private static async Task<Ok<JourneyResponse>> HandleAsync(
        Guid id,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var journey = await sender.Send(new StopJourneyCommand(tenantContext.TenantId, id), cancellationToken);
        return TypedResults.Ok(JourneyResponse.FromEntity(journey));
    }
}
