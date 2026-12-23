namespace InboxHero.JourneyService.EventHandlers;

public sealed class AnalyticsEventIngestedHandler(
    IJourneyExternalClients externalClients,
    SegmentTriggerMatcher segmentMatcher) : IRequestHandler<AnalyticsEventIngested>
{
    public async Task Handle(AnalyticsEventIngested request, CancellationToken cancellationToken)
    {
        if (request.EventType is not (AnalyticsEventType.EmailOpened or AnalyticsEventType.LinkClicked))
        {
            return;
        }

        var contacts = await externalClients.GetContactsByIdsAsync(
            request.TenantId, [request.ContactId], cancellationToken);

        if (contacts.TryGetValue(request.ContactId, out var contact))
        {
            await segmentMatcher.EvaluateForContactAsync(contact, behavioralOnly: true, cancellationToken);
        }
    }
}
