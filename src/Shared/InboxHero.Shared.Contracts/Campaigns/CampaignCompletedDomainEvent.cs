namespace InboxHero.Shared.Contracts.Campaigns;

public sealed record CampaignCompletedDomainEvent(
    Guid Id,
    Guid TenantId,
    int TotalRecipients,
    int EmailsSent,
    int EmailsFailed) : DomainEvent, IRequest;
