namespace InboxHero.CampaignService.Features.Campaigns.PauseCampaign;

public sealed class PauseCampaignEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/campaigns/{id:guid}/pause",
            async (Guid id, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                await HandleAsync(id, sender, tenantContext, cancellationToken))
            .Produces<CampaignResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Campaigns")
            .WithName(nameof(PauseCampaignEndpoint))
            .WithSummary("Pause a campaign")
            .WithDescription("Pauses a running campaign");
    }

    private async Task<Ok<CampaignResponse>> HandleAsync(
        Guid id,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var command = new PauseCampaignCommand(id, tenantContext.TenantId);
        var campaign = await sender.Send(command, cancellationToken);
        var response = new CampaignResponse(campaign);

        return TypedResults.Ok(response);
    }
}
