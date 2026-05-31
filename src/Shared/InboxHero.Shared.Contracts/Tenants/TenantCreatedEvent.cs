using InboxHero.Shared.Kernel.SeedWork;

using MediatR;

namespace InboxHero.Shared.Contracts.Tenants;

/// <summary>
/// Published by TenantManagementService when a new tenant is created.
/// Consumed by ContactManagementApi to provision an empty ContactSchema.
/// </summary>
public sealed record TenantCreatedEvent(
    Guid TenantId,
    string Name,
    DateTime OccurredOnUtc) : DomainEvent, IRequest;
