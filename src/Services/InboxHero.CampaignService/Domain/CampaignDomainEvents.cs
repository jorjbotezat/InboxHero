namespace InboxHero.CampaignService.Domain;

public sealed record CampaignCreatedDomainEvent(
    Guid Id,
    Guid TenantId,
    string Name,
    Guid TemplateId,
    Guid SegmentId,
    CampaignStatus Status) : DomainEvent, IRequest;

public sealed record CampaignScheduledDomainEvent(
    Guid Id,
    Guid TenantId,
    DateTime ScheduledAt) : DomainEvent, IRequest;

public sealed record CampaignPausedDomainEvent(
    Guid Id,
    Guid TenantId) : DomainEvent, IRequest;

public sealed record CampaignResumedDomainEvent(
    Guid Id,
    Guid TenantId) : DomainEvent, IRequest;

public sealed record CampaignCompletedDomainEvent(
    Guid Id,
    Guid TenantId,
    int TotalRecipients,
    int EmailsSent,
    int EmailsFailed) : DomainEvent, IRequest;

public sealed record CampaignCancelledDomainEvent(
    Guid Id,
    Guid TenantId) : DomainEvent, IRequest;

public sealed record CampaignFailedDomainEvent(
    Guid Id,
    Guid TenantId) : DomainEvent, IRequest;

public sealed record CampaignStartedDomainEvent(
    Guid Id,
    Guid TenantId,
    string CacheMetadataKey,
    string CacheContactsKey,
    string CacheContactsPendingKey,
    string CacheSegmentedKey,
    string CacheHtmlTemplateKey,
    string CacheLinksKey) : DomainEvent, IRequest;
