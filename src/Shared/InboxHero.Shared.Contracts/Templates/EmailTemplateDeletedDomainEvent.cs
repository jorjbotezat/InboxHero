using InboxHero.Shared.Kernel.SeedWork;

using MediatR;

namespace InboxHero.Shared.Contracts.Templates;

/// <summary>
/// Published by EmailTemplateService when a template is permanently deleted.
/// CampaignService consumes this to cancel scheduled campaigns that reference
/// the deleted template before they attempt to start sending.
/// </summary>
public sealed record EmailTemplateDeletedDomainEvent(
    Guid TenantId,
    Guid Id,
    DateTime? DeletedAt,
    DateTime OccurredOnUtc) : DomainEvent, IRequest;
