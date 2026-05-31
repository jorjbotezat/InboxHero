using InboxHero.Shared.Kernel.SeedWork;

using MediatR;

namespace InboxHero.TenantManagementService.Domain.Events;

public sealed record TenantCreatedEvent(Guid TenantId, string Name, DateTime OccurredOnUtc) : DomainEvent, IRequest;
