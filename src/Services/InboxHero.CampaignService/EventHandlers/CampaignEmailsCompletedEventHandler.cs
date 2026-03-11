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

        campaign.SetStats(request.TotalRecipients, request.EmailsSent, request.EmailsFailed);
        campaign.Complete();

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
