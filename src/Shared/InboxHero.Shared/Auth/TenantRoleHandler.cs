using InboxHero.Shared.TenantContext;
using Microsoft.AspNetCore.Authorization;

namespace InboxHero.Shared.Auth;

/// <summary>
/// Validates that the current user has at least one of the required tenant-level roles.
/// Checks against ITenantContext.Roles which contains roles for the active tenant.
/// </summary>
public sealed class TenantRoleHandler(ITenantContext tenantContext)
    : AuthorizationHandler<TenantRoleRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        TenantRoleRequirement requirement)
    {
        // Succeed if the user has ANY of the required roles for the current tenant
        if (requirement.Roles.Any(role => 
            tenantContext.Roles.Contains(role, StringComparer.OrdinalIgnoreCase)))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
