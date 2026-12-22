namespace InboxHero.JourneyService.Infrastructure.Execution;

public interface IJourneyEnrollmentRunner
{
    Task<JourneyEnrollment?> TryEnrollAndRunAsync(
        Journey journey,
        JourneyVersion version,
        ContactSearchDocument contact,
        CancellationToken cancellationToken = default);

    Task ProcessDueEnrollmentAsync(
        JourneyEnrollment enrollment,
        CancellationToken cancellationToken = default);

    Task HandleEmailSentAsync(
        Guid tenantId,
        Guid campaignId,
        Guid contactId,
        Guid enrollmentId,
        CancellationToken cancellationToken = default);

    Task HandleEmailFailedAsync(
        Guid tenantId,
        Guid campaignId,
        Guid contactId,
        Guid enrollmentId,
        string reason,
        CancellationToken cancellationToken = default);
}
