namespace InboxHero.CampaignService.Domain;

public sealed record CampaignCompletedDomainEvent(
    Guid Id,
    Guid TenantId,
    int TotalRecipients,
    int EmailsSent,
    int EmailsFailed) : CampaignDomainEvent, IRequest;
