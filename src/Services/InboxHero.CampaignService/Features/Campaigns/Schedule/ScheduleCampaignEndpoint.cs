using InboxHero.Shared.Auth;

namespace InboxHero.CampaignService.Features.Campaigns.Schedule;

public sealed class ScheduleCampaignEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/campaigns/{id:guid}/schedule",
            async (Guid id, ScheduleCampaignRequest request, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                await HandleAsync(id, request, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<CampaignResponse>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Campaigns")
            .WithName(nameof(ScheduleCampaignEndpoint))
            .WithSummary("Schedule a campaign")
            .WithDescription("Schedules a campaign to start at a specific time");
    }

    private async Task<Ok<CampaignResponse>> HandleAsync(
        Guid id,
        ScheduleCampaignRequest request,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var command = new ScheduleCampaignCommand(id, tenantContext.TenantId, request.ScheduledAt);
        var campaign = await sender.Send(command, cancellationToken);
        var response = new CampaignResponse(campaign);

        return TypedResults.Ok(response);
    }
}

public sealed record ScheduleCampaignRequest(
    [Required(ErrorMessage = "ScheduledAt is required")]
    DateTime ScheduledAt
);
