namespace InboxHero.EmailSendingService.Events;

public sealed record CampaignPausedDomainEvent(
    Guid Id,
    Guid TenantId) : DomainEvent, IRequest;
