using InboxHero.Shared.Kernel.SeedWork;

using MediatR;

namespace InboxHero.Shared.Contracts.Campaigns;

public sealed record CampaignStartedDomainEvent(
    Guid Id,
    Guid TenantId,
    string CacheMetadataKey,
    string CacheContactsKey,
    string CacheContactsPendingKey,
    string CacheSegmentedKey,
    string CacheHtmlTemplateKey,
    string CacheLinksKey) : DomainEvent, IRequest;
