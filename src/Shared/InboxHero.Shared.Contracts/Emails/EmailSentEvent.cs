using InboxHero.Shared.Kernel.SeedWork;

using MediatR;

namespace InboxHero.Shared.Contracts.Emails;

public sealed record EmailSentEvent(
    Guid CampaignId,
    Guid TenantId,
    Guid ContactId,
    DateTime SentAt) : DomainEvent, IRequest;
