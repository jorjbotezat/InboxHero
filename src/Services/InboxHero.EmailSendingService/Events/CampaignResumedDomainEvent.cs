namespace InboxHero.EmailSendingService.Events;

public sealed record CampaignResumedDomainEvent(
    Guid Id,
    Guid TenantId) : DomainEvent, IRequest;
