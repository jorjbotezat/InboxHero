namespace InboxHero.Shared.Auth;

/// <summary>
/// Validates that the current user has the required permission for the current tenant.
/// Resolves permissions from ITenantContext.Roles using the registered <see cref="IPermissionProvider"/>.
/// </summary>
public sealed class PermissionHandler(IPermissionProvider permissionProvider, ITenantContext tenantContext)
    : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        if (permissionProvider.HasPermission(tenantContext.Roles, requirement.Permission))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
