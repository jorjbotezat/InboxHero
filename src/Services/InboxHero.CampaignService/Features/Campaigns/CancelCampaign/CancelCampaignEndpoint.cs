namespace InboxHero.CampaignService.Features.Campaigns.CancelCampaign;

public sealed class CancelCampaignEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/campaigns/{id:guid}/cancel",
            async (Guid id, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                await HandleAsync(id, sender, tenantContext, cancellationToken))
            .Produces<CampaignResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Campaigns")
            .WithName(nameof(CancelCampaignEndpoint))
            .WithSummary("Cancel a campaign")
            .WithDescription("Cancels a campaign that is not yet completed or already cancelled");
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
