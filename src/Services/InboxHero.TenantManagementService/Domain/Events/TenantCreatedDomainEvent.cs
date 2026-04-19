using InboxHero.Shared.Kernel.SeedWork;

namespace InboxHero.TenantManagementService.Domain.Events;

public sealed record TenantCreatedDomainEvent(Guid TenantId, string Name) : DomainEvent;
