namespace InboxHero.CampaignService.Domain;

public sealed record AutomationJourneyCreatedDomainEvent(
    Guid Id,
    Guid TenantId,
    string Name,
    Guid SegmentId,
    JourneyStatus Status) : DomainEvent, IRequest;

public sealed record AutomationJourneyUpdatedDomainEvent(
    Guid Id,
    Guid TenantId,
    string Name,
    Guid SegmentId,
    JourneyStatus Status) : DomainEvent, IRequest;

public sealed record AutomationJourneyActivatedDomainEvent(
    Guid Id,
    Guid TenantId,
    DateTime ActivatedAtUtc) : DomainEvent, IRequest;

public sealed record AutomationJourneyPausedDomainEvent(
    Guid Id,
    Guid TenantId,
    DateTime PausedAtUtc) : DomainEvent, IRequest;
