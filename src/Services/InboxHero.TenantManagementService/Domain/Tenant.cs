using InboxHero.Shared.Kernel.SeedWork;
using InboxHero.TenantManagementService.Domain.Events;

namespace InboxHero.TenantManagementService.Domain;

/// <summary>
/// Represents a tenant (organisation) in InboxHero.
/// The <see cref="InboxHero.Shared.Kernel.SeedWork.Entity.Id"/> matches the Keycloak group GUID and the TenantId used
/// throughout the system.
/// </summary>
public sealed class Tenant : AuditableEntity, IAggregateRoot
{
    private readonly List<TenantMembership> _memberships = [];

    public string Name { get; private set; } = string.Empty;

    /// <summary>Navigation — all memberships that belong to this tenant.</summary>
    public IReadOnlyList<TenantMembership> Memberships => _memberships.AsReadOnly();

    /// <summary>EF Core parameterless constructor.</summary>
    private Tenant() { }

    /// <summary>
    /// Creates a <see cref="Tenant"/> with a caller-supplied <paramref name="id"/>.
    /// The id must match the corresponding Keycloak group GUID.
    /// </summary>
    public static Tenant Create(Guid id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var tenant = new Tenant
        {
            Id = id,
            Name = name
        };
        tenant.AddDomainEvent(new TenantCreatedEvent(tenant.Id, name, DateTime.UtcNow));
        return tenant;
    }

    /// <summary>
    /// Adds a membership to this tenant through the aggregate boundary.
    /// </summary>
    public TenantMembership AddMembership(string userId, string email, IReadOnlyList<string> roles)
    {
        var membership = TenantMembership.Create(Id, userId, email, [..roles]);
        _memberships.Add(membership);
        return membership;
    }
}
