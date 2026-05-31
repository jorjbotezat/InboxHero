namespace InboxHero.CampaignService.EventHandlers;

/// <summary>
/// Cancels any <see cref="CampaignStatus.Scheduled"/> campaigns that reference a deleted
/// template, preventing them from entering the Starting phase and failing at template fetch.
/// Campaigns already Running or Starting are warned — they carry a cached copy of the
/// template in Redis and may complete successfully, but the template is gone from the source.
/// </summary>
public sealed class EmailTemplateDeletedDomainEventHandler(
    CampaignDbContext dbContext,
    ILogger<EmailTemplateDeletedDomainEventHandler> logger)
    : IRequestHandler<EmailTemplateDeletedDomainEvent>
{
    public async Task Handle(EmailTemplateDeletedDomainEvent request, CancellationToken cancellationToken)
    {
        var affectedCampaigns = await dbContext.Campaigns
            .Where(c => c.TenantId == request.TenantId && c.TemplateId == request.Id)
            .ToListAsync(cancellationToken);

        if (affectedCampaigns.Count == 0)
        {
            return;
        }

        foreach (var campaign in affectedCampaigns)
        {
            if (campaign.Status == CampaignStatus.Scheduled)
            {
                campaign.Cancel();
                logger.LogWarning(
                    "Cancelled scheduled campaign because its template was deleted. " +
                    "CampaignId={CampaignId} TemplateId={TemplateId} TenantId={TenantId}",
                    campaign.Id, request.Id, request.TenantId);
            }
            else if (campaign.Status is CampaignStatus.Starting or CampaignStatus.Running)
            {
                logger.LogWarning(
                    "Template deleted while campaign is {Status} — it will use the Redis-cached copy. " +
                    "CampaignId={CampaignId} TemplateId={TemplateId} TenantId={TenantId}",
                    campaign.Status, campaign.Id, request.Id, request.TenantId);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
