namespace InboxHero.CampaignService.Domain;

// Events consumed only within CampaignService — not shared across services.
// Cross-service events (CampaignStartedDomainEvent, CampaignPausedDomainEvent,
// CampaignResumedDomainEvent, CampaignCancelledDomainEvent) live in
// InboxHero.Shared.Contracts.Campaigns to prevent type duplication.

public closed record class CampaignDomainEvent : DomainEvent;
