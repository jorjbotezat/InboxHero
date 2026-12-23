namespace InboxHero.EmailSendingService.EventHandlers;

public sealed class JourneyEmailBatchQueuedEventHandler(
    IRequiredActor<JourneyBatchCoordinatorActor> journeyBatchCoordinator,
    ILogger<JourneyEmailBatchQueuedEventHandler> logger)
    : IRequestHandler<JourneyEmailBatchQueuedEvent>
{
    public async Task Handle(JourneyEmailBatchQueuedEvent request, CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "Received JourneyEmailBatchQueuedEvent. BatchId={BatchId} JourneyId={JourneyId} CampaignId={CampaignId} Recipients={Count}",
            request.BatchId, request.JourneyId, request.CampaignId, request.RecipientCount);

        var actor = await journeyBatchCoordinator.GetAsync(cancellationToken);
        actor.Tell(new ProcessJourneyEmailBatch(
            request.BatchId,
            request.JourneyId,
            request.CampaignId,
            request.TenantId,
            request.CacheMetadataKey,
            request.CacheContactsKey,
            request.CacheContactsPendingKey,
            request.CacheHtmlTemplateKey,
            request.CacheLinksKey,
            request.RecipientCount));
    }
}
