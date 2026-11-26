namespace InboxHero.CampaignService.Domain;

public sealed record CampaignFailedDomainEvent(
    Guid Id,
    Guid TenantId) : CampaignDomainEvent, IRequest;
