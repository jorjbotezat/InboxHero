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
    public IReadOnlyCollection<TenantMembership> Memberships => _memberships.AsReadOnly();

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
        tenant.AddDomainEvent(new TenantCreatedDomainEvent(tenant.Id, name));
        return tenant;
    }

    /// <summary>
    /// Adds a membership to this tenant through the aggregate boundary.
    /// </summary>
    public TenantMembership AddMembership(string userId, string email, IReadOnlyCollection<string> roles)
    {
        if (_memberships.Any(m => m.UserId == userId))
        {
            throw new ConflictException($"User with ID {userId} is already a member of tenant {Id}.");
        }

        var membership = TenantMembership.Create(Id, userId, email, roles);
        _memberships.Add(membership);
        return membership;
    }

    /// <summary>
    /// Updates roles for a membership through the aggregate boundary.
    /// </summary>
    public void UpdateMembershipRoles(string userId, IReadOnlyCollection<string> roles)
    {
        var membership = _memberships.FirstOrDefault(m => m.UserId == userId)
            ?? throw new NotFoundException($"Membership for user {userId} in tenant {Id} not found");

        membership.UpdateRoles(roles);
    }

    /// <summary>
    /// Removes a membership from this tenant through the aggregate boundary.
    /// </summary>
    public void RemoveMembership(string userId)
    {
        var membership = _memberships.FirstOrDefault(m => m.UserId == userId)
            ?? throw new NotFoundException($"Membership for user {userId} in tenant {Id} not found");

        _memberships.Remove(membership);
    }
}
