using InboxHero.Shared.Kernel.SeedWork;

namespace InboxHero.TenantManagementService.Domain.Events;

public sealed record InvitationRevokedDomainEvent(Guid InvitationId, Guid TenantId) : DomainEvent;
