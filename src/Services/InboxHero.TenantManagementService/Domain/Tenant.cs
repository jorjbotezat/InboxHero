using InboxHero.Shared.Kernel.SeedWork;

namespace InboxHero.TenantManagementService.Domain;

/// <summary>
/// Represents a tenant (organisation) in InboxHero.
/// The <see cref="InboxHero.Shared.Kernel.SeedWork.Entity.Id"/> matches the Keycloak group GUID and the TenantId used
/// throughout the system.
/// </summary>
public sealed class Tenant : AuditableEntity, IAggregateRoot
{
    public string Name { get; private set; } = string.Empty;

    /// <summary>Navigation — all memberships that belong to this tenant.</summary>
    public ICollection<TenantMembership> Memberships { get; private set; } = [];

    /// <summary>EF Core parameterless constructor.</summary>
    private Tenant() { }

    /// <summary>
    /// Creates a <see cref="Tenant"/> with a caller-supplied <paramref name="id"/>.
    /// The id must match the corresponding Keycloak group GUID.
    /// </summary>
    public static Tenant Create(Guid id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new Tenant
        {
            Id = id,
            TenantId = id,   // self-referential: Tenant's tenant context is itself
            Name = name
            // CreatedAt and Version initialised by AuditableEntity defaults
        };
    }
}
