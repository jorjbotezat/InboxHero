namespace InboxHero.CampaignService.Domain;

public sealed record JourneyInstanceCreatedDomainEvent(
    Guid Id,
    Guid TenantId,
    Guid JourneyId,
    Guid ContactId,
    JourneyContactEventType TriggeredBy,
    DateTime StartedAtUtc) : DomainEvent, IRequest;
