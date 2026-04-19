using InboxHero.Shared.Kernel.SeedWork;

namespace InboxHero.TenantManagementService.Domain.Events;

public sealed record InvitationAcceptedDomainEvent(Guid InvitationId, Guid TenantId, string InviteeEmail) : DomainEvent;
