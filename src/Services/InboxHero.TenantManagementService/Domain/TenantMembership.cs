namespace InboxHero.TenantManagementService.Domain;

/// <summary>
/// Represents a user's membership in a tenant with associated roles.
/// UserId is the Keycloak sub claim.
/// </summary>
public sealed class TenantMembership
{
    public Guid Id { get; init; }
    public Guid TenantId { get; init; }
    public string UserId { get; init; } = string.Empty;
    public string UserEmail { get; init; } = string.Empty;
    public string[] Roles { get; private set; } = [];

    /// <summary>Navigation — the tenant this membership belongs to.</summary>
    public Tenant Tenant { get; private set; } = null!;

    public static TenantMembership Create(Guid tenantId, string userId, string userEmail, string[] roles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(userEmail);
        return new TenantMembership
        {
            TenantId = tenantId,
            UserId = userId,
            UserEmail = userEmail.Trim().ToLowerInvariant(),
            Roles = roles
        };
    }

    /// <summary>
    /// Creates a <see cref="TenantMembership"/> with an explicit, caller-supplied Id.
    /// Use this overload only when a stable, known Id is required (e.g. dev seed data).
    /// </summary>
    public static TenantMembership CreateWithId(Guid id, Guid tenantId, string userId, string userEmail, string[] roles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(userEmail);
        return new TenantMembership
        {
            Id = id,
            TenantId = tenantId,
            UserId = userId,
            UserEmail = userEmail.Trim().ToLowerInvariant(),
            Roles = roles
        };
    }

    public void UpdateRoles(string[] roles) => Roles = roles;
}
