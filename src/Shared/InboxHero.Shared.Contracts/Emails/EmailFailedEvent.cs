namespace InboxHero.Shared.Contracts.Emails;

public sealed record EmailFailedEvent(
    Guid CampaignId,
    Guid TenantId,
    Guid ContactId,
    string Reason,
    DateTime FailedAt,
    Guid? JourneyEnrollmentId = null) : DomainEvent, IRequest;
