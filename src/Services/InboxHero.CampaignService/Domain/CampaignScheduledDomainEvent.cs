namespace InboxHero.CampaignService.Domain;

public sealed record CampaignScheduledDomainEvent(
    Guid Id,
    Guid TenantId,
    DateTime ScheduledAt) : CampaignDomainEvent, IRequest;
