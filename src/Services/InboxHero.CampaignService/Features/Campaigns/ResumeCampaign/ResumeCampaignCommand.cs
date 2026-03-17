namespace InboxHero.CampaignService.Features.Campaigns.ResumeCampaign;

public sealed record ResumeCampaignCommand(Guid CampaignId, Guid TenantId) : IRequest<Campaign>;

public sealed class ResumeCampaignCommandHandler(
    CampaignDbContext dbContext,
    ILogger<ResumeCampaignCommandHandler> logger) : IRequestHandler<ResumeCampaignCommand, Campaign>
{
    public async Task<Campaign> Handle(ResumeCampaignCommand request, CancellationToken cancellationToken)
    {
        var campaign = await dbContext.Campaigns
            .FirstOrDefaultAsync(c => c.Id == request.CampaignId && c.TenantId == request.TenantId, cancellationToken);

        if (campaign is null)
        {
            logger.LogWarning("Campaign not found. CampaignId={CampaignId}", request.CampaignId);
            throw new NotFoundException($"Campaign with ID {request.CampaignId} not found.");
        }

        campaign.Resume();

        dbContext.Campaigns.Update(campaign);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Campaign resumed. CampaignId={CampaignId}", campaign.Id);

        return campaign;
    }
}
