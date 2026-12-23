namespace InboxHero.CampaignService.EventHandlers;

public sealed class JourneyBatchEmailsCompletedEventHandler(
    CampaignDbContext dbContext,
    ILogger<JourneyBatchEmailsCompletedEventHandler> logger)
    : IRequestHandler<JourneyBatchEmailsCompletedEvent>
{
    public async Task Handle(JourneyBatchEmailsCompletedEvent request, CancellationToken cancellationToken)
    {
        var campaign = await dbContext.Campaigns
            .FirstOrDefaultAsync(c => c.Id == request.CampaignId && c.TenantId == request.TenantId, cancellationToken);

        if (campaign is null)
        {
            logger.LogWarning(
                "JourneyStep campaign {CampaignId} not found for tenant {TenantId} — ignoring batch completion event",
                request.CampaignId, request.TenantId);
            return;
        }

        campaign.IncrementStats(request.TotalRecipients, request.EmailsSent, request.EmailsFailed);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Updated JourneyStep campaign {CampaignId} stats (+{Sent} sent, +{Failed} failed) for batch {BatchId}",
            request.CampaignId, request.EmailsSent, request.EmailsFailed, request.BatchId);
    }
}
