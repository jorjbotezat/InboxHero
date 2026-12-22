namespace InboxHero.JourneyService.EventHandlers;

public sealed class EmailSentEventHandler(
    IJourneyEnrollmentRunner runner) : IRequestHandler<EmailSentEvent>
{
    public Task Handle(EmailSentEvent request, CancellationToken cancellationToken) =>
        request.JourneyEnrollmentId is Guid enrollmentId
            ? runner.HandleEmailSentAsync(request.TenantId, request.CampaignId, request.ContactId, enrollmentId, cancellationToken)
            : Task.CompletedTask;
}
