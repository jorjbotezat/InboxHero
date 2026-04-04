using Microsoft.AspNetCore.Authorization;

namespace InboxHero.Shared.Auth;

/// <summary>
/// Authorization requirement that validates the user has at least one of the specified tenant-level roles.
/// Supports both single-role and multi-role (any-of) semantics.
/// </summary>
public sealed class TenantRoleRequirement : IAuthorizationRequirement
{
    public TenantRoleRequirement(params string[] roles)
    {
        if (roles.Length == 0)
            throw new ArgumentException("At least one role must be specified.", nameof(roles));

        Roles = roles;
    }

    /// <summary>
    /// The roles to validate. User must have AT LEAST ONE of these roles for the current tenant.
    /// </summary>
    public string[] Roles { get; }
}
