using InboxHero.Shared.Auth;

namespace InboxHero.CampaignService.Features.Campaigns.Cancel;

public sealed class CancelCampaignEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/campaigns/{id:guid}/cancel",
            async (Guid id, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                await HandleAsync(id, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<CampaignResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithTags("Campaigns")
            .WithName(nameof(CancelCampaignEndpoint))
            .WithSummary("Cancel a campaign")
            .WithDescription("Cancels a campaign only if it is not yet completed and not already cancelled");
    }

    private async Task<Ok<CampaignResponse>> HandleAsync(
        Guid id,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var command = new CancelCampaignCommand(id, tenantContext.TenantId);
        var campaign = await sender.Send(command, cancellationToken);
        var response = new CampaignResponse(campaign);

        return TypedResults.Ok(response);
    }
}
