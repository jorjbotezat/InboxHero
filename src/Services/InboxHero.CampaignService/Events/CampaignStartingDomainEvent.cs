namespace InboxHero.CampaignService.Events;

public sealed record CampaignStartingDomainEvent : DomainEvent, IRequest
{
    public Guid CampaignId { get; init; }
    public Guid TenantId { get; init; }
}
