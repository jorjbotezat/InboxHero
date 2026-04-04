using InboxHero.Shared.Auth;

namespace InboxHero.CampaignService.Features.Campaigns.Get;

public sealed class GetCampaignEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/campaigns/{id:guid}",
            async (Guid id, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                await HandleAsync(id, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<CampaignResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Campaigns")
            .WithName("GetCampaignEndpoint")
            .WithSummary("Get campaign by ID")
            .WithDescription("Retrieves a single campaign by its ID");
    }

    private async Task<Ok<CampaignResponse>> HandleAsync(
        Guid id,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var query = new GetCampaignQuery(id, tenantContext.TenantId);
        var campaign = await sender.Send(query, cancellationToken);
        var response = new CampaignResponse(campaign);

        return TypedResults.Ok(response);
    }
}
