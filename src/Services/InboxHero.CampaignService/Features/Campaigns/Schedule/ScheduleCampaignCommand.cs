namespace InboxHero.CampaignService.Features.Campaigns.Schedule;

public sealed record ScheduleCampaignCommand(Guid CampaignId, Guid TenantId, DateTime ScheduledAt) : IRequest<Campaign>;

public sealed class ScheduleCampaignCommandHandler(
    CampaignDbContext dbContext,
    ILogger<ScheduleCampaignCommandHandler> logger) : IRequestHandler<ScheduleCampaignCommand, Campaign>
{
    public async Task<Campaign> Handle(ScheduleCampaignCommand request, CancellationToken cancellationToken)
    {
        var campaign = await dbContext.Campaigns
            .FirstOrDefaultAsync(c => c.Id == request.CampaignId && c.TenantId == request.TenantId, cancellationToken);

        if (campaign is null)
        {
            logger.LogWarning("Campaign not found. CampaignId={CampaignId}", request.CampaignId);
            throw new NotFoundException($"Campaign with ID {request.CampaignId} not found.");
        }

        campaign.Schedule(request.ScheduledAt);

        dbContext.Campaigns.Update(campaign);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Campaign scheduled. CampaignId={CampaignId}, ScheduledAt={ScheduledAt}", 
            campaign.Id, request.ScheduledAt);

        return campaign;
    }
}
