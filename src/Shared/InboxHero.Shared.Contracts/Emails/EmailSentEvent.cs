namespace InboxHero.Shared.Contracts.Emails;

public sealed record EmailSentEvent(
    Guid CampaignId,
    Guid TenantId,
    Guid ContactId,
    DateTime SentAt,
    Guid? JourneyEnrollmentId = null) : DomainEvent, IRequest;
