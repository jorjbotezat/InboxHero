using InboxHero.Shared.TenantContext;
using Microsoft.AspNetCore.Authorization;

namespace InboxHero.Shared.Auth;

public sealed class TenantRoleHandler(ITenantContext tenantContext)
    : AuthorizationHandler<TenantRoleRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        TenantRoleRequirement requirement)
    {
        if (tenantContext.Roles.Contains(requirement.Role, StringComparer.OrdinalIgnoreCase))
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}
