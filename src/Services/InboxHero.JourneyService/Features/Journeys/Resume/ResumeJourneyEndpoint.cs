namespace InboxHero.JourneyService.Features.Journeys.Resume;

public sealed class ResumeJourneyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/journeys/{id:guid}/resume", HandleAsync)
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<JourneyResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound)
            .WithTags("Journeys")
            .WithName(nameof(ResumeJourneyEndpoint))
            .WithSummary("Resume a paused journey");

    private static async Task<Ok<JourneyResponse>> HandleAsync(
        Guid id,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var journey = await sender.Send(new ResumeJourneyCommand(tenantContext.TenantId, id), cancellationToken);
        return TypedResults.Ok(JourneyResponse.FromEntity(journey));
    }
}
