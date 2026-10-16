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
        tenant.AddDomainEvent(new TenantCreatedDomainEvent(tenant.Id, name));
        return tenant;
    }

    /// <summary>
    /// Adds a membership to this tenant through the aggregate boundary.
    /// </summary>
    public TenantMembership AddMembership(string userId, string email, IReadOnlyList<string> roles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        var membership = TenantMembership.Create(Id, userId, email.Trim().ToLowerInvariant(), [..roles]);
        _memberships.Add(membership);
        return membership;
    }

    /// <summary>
    /// Updates roles for an existing membership within this tenant aggregate boundary.
    /// Prevents removing the TenantOwner role if this member is the sole owner.
    /// </summary>
    public TenantMembership UpdateMembershipRoles(string userId, IReadOnlyList<string> roles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        var membership = _memberships.FirstOrDefault(m => m.UserId == userId)
            ?? throw new NotFoundException($"Membership for user {userId} not found in tenant {Id}.");

        var isRemovingOwner = membership.Roles.Contains(InboxHeroRoles.TenantOwner, StringComparer.OrdinalIgnoreCase) &&
                              !roles.Contains(InboxHeroRoles.TenantOwner, StringComparer.OrdinalIgnoreCase);

        if (isRemovingOwner)
        {
            var otherOwnerExists = _memberships.Any(m =>
                m.UserId != userId &&
                m.Roles.Contains(InboxHeroRoles.TenantOwner, StringComparer.OrdinalIgnoreCase));

            if (!otherOwnerExists)
            {
                throw new BadRequestException("Cannot remove the Tenant Owner role from the last owner of the workspace.");
            }
        }

        membership.UpdateRoles([..roles]);
        return membership;
    }

    /// <summary>
    /// Removes a membership from this tenant through the aggregate boundary.
    /// Prevents removing the sole TenantOwner of the workspace.
    /// </summary>
    public TenantMembership RemoveMembership(string userId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        var membership = _memberships.FirstOrDefault(m => m.UserId == userId)
            ?? throw new NotFoundException($"Membership for user {userId} not found in tenant {Id}.");

        if (membership.Roles.Contains(InboxHeroRoles.TenantOwner, StringComparer.OrdinalIgnoreCase))
        {
            var otherOwnerExists = _memberships.Any(m =>
                m.UserId != userId &&
                m.Roles.Contains(InboxHeroRoles.TenantOwner, StringComparer.OrdinalIgnoreCase));

            if (!otherOwnerExists)
            {
                throw new BadRequestException("Cannot remove the last Tenant Owner of the workspace.");
            }
        }

        _memberships.Remove(membership);
        return membership;
    }
}

