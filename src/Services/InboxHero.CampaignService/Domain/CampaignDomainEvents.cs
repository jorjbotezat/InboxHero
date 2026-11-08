namespace InboxHero.CampaignService.Domain;

// Events consumed only within CampaignService — not shared across services.
// Cross-service events (CampaignStartedDomainEvent, CampaignPausedDomainEvent,
// CampaignResumedDomainEvent, CampaignCancelledDomainEvent) live in
// InboxHero.Shared.Contracts.Campaigns to prevent type duplication.

public closed record class CampaignDomainEvent : DomainEvent;

public sealed record CampaignCreatedDomainEvent(
    Guid Id,
    Guid TenantId,
    string Name,
    Guid TemplateId,
    Guid SegmentId,
    CampaignStatus Status) : CampaignDomainEvent, IRequest;

public sealed record CampaignScheduledDomainEvent(
    Guid Id,
    Guid TenantId,
    DateTime ScheduledAt) : CampaignDomainEvent, IRequest;

public sealed record CampaignCompletedDomainEvent(
    Guid Id,
    Guid TenantId,
    int TotalRecipients,
    int EmailsSent,
    int EmailsFailed) : CampaignDomainEvent, IRequest;

public sealed record CampaignFailedDomainEvent(
    Guid Id,
    Guid TenantId) : CampaignDomainEvent, IRequest;
