namespace InboxHero.TenantManagementService.Infrastructure;

/// <summary>
/// Manages the leaf Keycloak groups which grant tenant-scoped roles.
/// </summary>
public interface IKeycloakTenantGroupAdministration
{
    /// <summary>Ensures the hierarchy and the requested role leaf groups exist.</summary>
    Task EnsureRoleGroupsAsync(Guid tenantId, IReadOnlyCollection<string> roles, CancellationToken ct);

    /// <summary>Gets the user's direct role leaf memberships for one tenant only.</summary>
    Task<IReadOnlyList<string>> GetUserTenantRoleGroupsAsync(string userId, Guid tenantId, CancellationToken ct);

    /// <summary>
    /// Replaces only this tenant's direct tenant-role group memberships for a user.
    /// Memberships belonging to every other tenant are left intact.
    /// </summary>
    Task<KeycloakTenantRoleMembershipChange> ReplaceUserTenantRoleGroupsAsync(
        string userId,
        Guid tenantId,
        IReadOnlyCollection<string> roles,
        CancellationToken ct);

    /// <summary>Removes only this tenant's role leaf memberships for a user.</summary>
    Task<KeycloakTenantRoleMembershipChange> RemoveUserTenantRoleGroupsAsync(
        string userId,
        Guid tenantId,
        CancellationToken ct);
}

/// <summary>Captures the prior groups so a caller can compensate a later SQL failure.</summary>
public sealed record KeycloakTenantRoleMembershipChange(IReadOnlyList<string> PreviousRoles);
