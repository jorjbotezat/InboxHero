namespace InboxHero.CampaignService.EventHandlers;

public sealed class CampaignFailedEventHandler(
    CampaignDbContext dbContext,
    ILogger<CampaignFailedEventHandler> logger)
    : IRequestHandler<CampaignFailedEvent>
{
    public async Task Handle(CampaignFailedEvent request, CancellationToken cancellationToken)
    {
        var campaign = await dbContext.Campaigns
            .FirstOrDefaultAsync(c => c.Id == request.CampaignId && c.TenantId == request.TenantId, cancellationToken);

        if (campaign is null)
        {
            logger.LogWarning(
                "Campaign {CampaignId} not found for tenant {TenantId} — ignoring failure event ({Reason})",
                request.CampaignId, request.TenantId, request.Reason);
            return;
        }

        if (campaign.Status is not (CampaignStatus.Starting or CampaignStatus.Running))
        {
            logger.LogWarning(
                "Campaign {CampaignId} is in status {Status} — ignoring CampaignFailedEvent ({Reason})",
                request.CampaignId, campaign.Status, request.Reason);
            return;
        }

        logger.LogError(
            "Marking campaign {CampaignId} as Failed: {Reason}",
            request.CampaignId, request.Reason);

        campaign.Failed();
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
