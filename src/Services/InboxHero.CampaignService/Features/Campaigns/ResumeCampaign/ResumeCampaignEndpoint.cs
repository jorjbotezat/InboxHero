namespace InboxHero.CampaignService.Features.Campaigns.ResumeCampaign;

public sealed class ResumeCampaignEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/campaigns/{id:guid}/resume",
            async (Guid id, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                await HandleAsync(id, sender, tenantContext, cancellationToken))
            .Produces<CampaignResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Campaigns")
            .WithName(nameof(ResumeCampaignEndpoint))
            .WithSummary("Resume a campaign")
            .WithDescription("Resumes a paused campaign");
    }

    private async Task<Ok<CampaignResponse>> HandleAsync(
        Guid id,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var command = new ResumeCampaignCommand(id, tenantContext.TenantId);
        var campaign = await sender.Send(command, cancellationToken);
        var response = new CampaignResponse(campaign);

        return TypedResults.Ok(response);
    }
}
