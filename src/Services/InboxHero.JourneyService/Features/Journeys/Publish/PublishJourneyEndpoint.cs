namespace InboxHero.JourneyService.Features.Journeys.Publish;

public sealed class PublishJourneyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/journeys/{id:guid}/publish", HandleAsync)
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<JourneyResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound)
            .WithTags("Journeys")
            .WithName(nameof(PublishJourneyEndpoint))
            .WithSummary("Validate and publish a new immutable Journey version");

    private static async Task<Ok<JourneyResponse>> HandleAsync(
        Guid id,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var journey = await sender.Send(new PublishJourneyCommand(tenantContext.TenantId, id), cancellationToken);
        return TypedResults.Ok(JourneyResponse.FromEntity(journey));
    }
}
