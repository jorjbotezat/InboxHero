namespace InboxHero.TenantManagementService.Infrastructure.Keycloak;

public interface IKeycloakService
{
    Task<KeycloakUser> EnsureUserExistsByEmailAsync(string email, CancellationToken ct = default);
    Task<KeycloakUser?> GetUserByEmailAsync(string email, CancellationToken ct = default);
    Task<KeycloakUser?> GetUserByIdAsync(string userId, CancellationToken ct = default);
    Task<bool> RequiresPasswordSetupAsync(string userId, CancellationToken ct = default);
    Task SendExecuteActionsEmailAsync(string userId, string clientId, string redirectUri, IEnumerable<string> actions, CancellationToken ct = default);
    Task EnsureTenantRoleGroupsAsync(Guid tenantId, IEnumerable<string> roles, CancellationToken ct = default);
    Task SetUserTenantRolesAsync(string userId, Guid tenantId, IEnumerable<string> roles, CancellationToken ct = default);
    Task RemoveUserFromTenantAsync(string userId, Guid tenantId, CancellationToken ct = default);
}
