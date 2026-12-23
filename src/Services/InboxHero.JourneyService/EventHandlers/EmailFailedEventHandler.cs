namespace InboxHero.JourneyService.EventHandlers;

public sealed class EmailFailedEventHandler(
    IJourneyEnrollmentRunner runner) : IRequestHandler<EmailFailedEvent>
{
    public Task Handle(EmailFailedEvent request, CancellationToken cancellationToken) =>
        request.JourneyEnrollmentId is Guid enrollmentId
            ? runner.HandleEmailFailedAsync(request.TenantId, request.CampaignId, request.ContactId, enrollmentId, request.Reason, cancellationToken)
            : Task.CompletedTask;
}
