namespace InboxHero.CampaignService.Features.Campaigns.PauseCampaign;

public sealed record PauseCampaignCommand(Guid CampaignId, Guid TenantId) : IRequest<Campaign>;

public sealed class PauseCampaignCommandHandler(
    CampaignDbContext dbContext,
    ILogger<PauseCampaignCommandHandler> logger) : IRequestHandler<PauseCampaignCommand, Campaign>
{
    public async Task<Campaign> Handle(PauseCampaignCommand request, CancellationToken cancellationToken)
    {
        var campaign = await dbContext.Campaigns
            .FirstOrDefaultAsync(c => c.Id == request.CampaignId && c.TenantId == request.TenantId, cancellationToken);

        if (campaign is null)
        {
            logger.LogWarning("Campaign not found. CampaignId={CampaignId}", request.CampaignId);
            throw new NotFoundException($"Campaign with ID {request.CampaignId} not found.");
        }

        campaign.Pause();

        dbContext.Campaigns.Update(campaign);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Campaign paused. CampaignId={CampaignId}", campaign.Id);

        return campaign;
    }
}
