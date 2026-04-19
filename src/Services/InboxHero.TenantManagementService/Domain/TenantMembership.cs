namespace InboxHero.TenantManagementService.Domain;

/// <summary>
/// Represents a user's membership in a tenant with associated roles.
/// UserId is the Keycloak sub claim.
/// </summary>
public sealed class TenantMembership
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid TenantId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string UserId { get; init; } = string.Empty;
    public string UserEmail { get; init; } = string.Empty;
    public string[] Roles { get; private set; } = [];

    public static TenantMembership Create(Guid tenantId, string name, string userId, string userEmail, string[] roles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(userEmail);
        return new TenantMembership
        {
            TenantId = tenantId,
            Name = name,
            UserId = userId,
            UserEmail = userEmail,
            Roles = roles
        };
    }

    /// <summary>
    /// Creates a <see cref="TenantMembership"/> with an explicit, caller-supplied Id.
    /// Use this overload only when a stable, known Id is required (e.g. dev seed data).
    /// </summary>
    public static TenantMembership CreateWithId(Guid id, Guid tenantId, string name, string userId, string userEmail, string[] roles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(userEmail);
        return new TenantMembership
        {
            Id = id,
            TenantId = tenantId,
            Name = name,
            UserId = userId,
            UserEmail = userEmail,
            Roles = roles
        };
    }

    public void UpdateRoles(string[] roles) => Roles = roles;
}
