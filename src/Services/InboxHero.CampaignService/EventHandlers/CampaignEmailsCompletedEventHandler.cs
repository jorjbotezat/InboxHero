using InboxHero.CampaignService.Domain;
using InboxHero.CampaignService.Events;
using CampaignEmailsCompletedEvent = InboxHero.CampaignService.Events.CampaignEmailsCompletedEvent;

namespace InboxHero.CampaignService.EventHandlers;

public sealed class CampaignEmailsCompletedEventHandler(
    CampaignDbContext dbContext,
    ILogger<CampaignEmailsCompletedEventHandler> logger)
    : IRequestHandler<CampaignEmailsCompletedEvent>
{
    public async Task Handle(CampaignEmailsCompletedEvent request, CancellationToken cancellationToken)
    {
        var campaign = await dbContext.Campaigns
            .FirstOrDefaultAsync(c => c.Id == request.CampaignId && c.TenantId == request.TenantId, cancellationToken);

        if (campaign is null)
        {
            logger.LogWarning("Campaign {CampaignId} not found for tenant {TenantId} — ignoring completion event",
                request.CampaignId, request.TenantId);
            return;
        }

        // Always record stats regardless of current status.
        campaign.SetStats(request.TotalRecipients, request.EmailsSent, request.EmailsFailed);

        // Complete() throws if status ≠ Running. A CampaignEmailsCompletedEvent can arrive after
        // the user has cancelled the campaign (or after a restart where the status was already
        // advanced), so we guard here rather than letting the consumer retry indefinitely.
        if (campaign.Status != CampaignStatus.Running)
        {
            logger.LogWarning(
                "Campaign {CampaignId} is in status {Status} — skipping Complete(); stats recorded",
                request.CampaignId, campaign.Status);
            await dbContext.SaveChangesAsync(cancellationToken);
            return;
        }

        campaign.Complete();
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
