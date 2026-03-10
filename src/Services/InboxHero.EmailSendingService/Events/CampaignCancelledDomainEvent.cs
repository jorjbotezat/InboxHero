namespace InboxHero.EmailSendingService.Events;

public sealed record CampaignCancelledDomainEvent(
    Guid Id,
    Guid TenantId) : DomainEvent, IRequest;
