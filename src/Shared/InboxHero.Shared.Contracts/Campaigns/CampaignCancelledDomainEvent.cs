using InboxHero.Shared.Kernel.SeedWork;

using MediatR;

namespace InboxHero.Shared.Contracts.Campaigns;

public sealed record CampaignCancelledDomainEvent(
    Guid Id,
    Guid TenantId) : DomainEvent, IRequest;
