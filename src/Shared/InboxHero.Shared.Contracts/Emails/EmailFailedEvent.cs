using InboxHero.Shared.Kernel.SeedWork;

using MediatR;

namespace InboxHero.Shared.Contracts.Emails;

public sealed record EmailFailedEvent(
    Guid CampaignId,
    Guid TenantId,
    Guid ContactId,
    string Reason,
    DateTime FailedAt) : DomainEvent, IRequest;
