namespace InboxHero.CampaignService.Domain;

public sealed record CampaignCreatedDomainEvent(
    Guid Id,
    Guid TenantId,
    string Name,
    Guid TemplateId,
    Guid? SegmentId,
    CampaignStatus Status) : CampaignDomainEvent, IRequest;
