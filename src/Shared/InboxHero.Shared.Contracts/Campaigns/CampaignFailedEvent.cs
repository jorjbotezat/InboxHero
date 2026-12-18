namespace InboxHero.Shared.Contracts.Campaigns;

public sealed record CampaignFailedEvent(
    Guid CampaignId,
    Guid TenantId,
    string Reason,
    DateTime FailedAt) : DomainEvent, IRequest;
