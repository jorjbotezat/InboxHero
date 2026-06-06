namespace InboxHero.CampaignService.Features.Journeys.Activate;

public sealed class ActivateJourneyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/journeys/{id:guid}/activate",
            async (Guid id, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                await HandleAsync(id, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<JourneyResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Journeys")
            .WithName(nameof(ActivateJourneyEndpoint))
            .WithSummary("Activate journey")
            .WithDescription("Activates a journey.");
    }

    private static async Task<Ok<JourneyResponse>> HandleAsync(
        Guid id,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var journey = await sender.Send(new ActivateJourneyCommand(id, tenantContext.TenantId), cancellationToken);
        return TypedResults.Ok(JourneyResponse.FromEntity(journey));
    }
}
