namespace InboxHero.CampaignService.Features.Campaigns.CancelCampaign;

public sealed record CancelCampaignCommand(Guid CampaignId, Guid TenantId) : IRequest<Campaign>;

public sealed class CancelCampaignCommandHandler(
    CampaignDbContext dbContext,
    ILogger<CancelCampaignCommandHandler> logger) : IRequestHandler<CancelCampaignCommand, Campaign>
{
    public async Task<Campaign> Handle(CancelCampaignCommand request, CancellationToken cancellationToken)
    {
        var campaign = await dbContext.Campaigns
            .FirstOrDefaultAsync(c => c.Id == request.CampaignId && c.TenantId == request.TenantId, cancellationToken);

        if (campaign is null)
        {
            logger.LogWarning("Campaign not found. CampaignId={CampaignId}", request.CampaignId);
            throw new NotFoundException($"Campaign with ID {request.CampaignId} not found.");
        }

        campaign.Cancel();

        dbContext.Campaigns.Update(campaign);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Campaign cancelled. CampaignId={CampaignId}", campaign.Id);

        return campaign;
    }
}
