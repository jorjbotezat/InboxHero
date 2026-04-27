namespace InboxHero.TenantManagementService.Infrastructure.Keycloak;

public interface IKeycloakService
{
    Task<KeycloakUser> GetUserByEmailAsync(
        string email,
        CancellationToken ct);

    Task<KeycloakUser> GetUserByIdAsync(
        string userId,
        CancellationToken ct);

    Task<KeycloakUser> EnsureUserExistsByEmailAsync(
        string email,
        CancellationToken ct);

    Task<bool> RequiresPasswordSetupAsync(
        string userId,
        CancellationToken ct);

    Task<string> GetTenantGroupIdAsync(
        Guid tenantId,
        CancellationToken ct);

    Task<bool> IsUserInGroupAsync(
        string userId,
        string groupId,
        CancellationToken ct);

    Task AddUserToGroupAsync(
        string userId,
        string groupId,
        CancellationToken ct);

    Task RemoveUserFromGroupAsync(
        string userId,
        string groupId,
        CancellationToken ct);

    Task UpdateUserAttributesAsync(
        string userId,
        Dictionary<string, string[]> attributes,
        CancellationToken ct);

    Task UpdateMembershipAttributesAsync(
        string userId,
        IReadOnlyCollection<TenantMembership> memberships,
        CancellationToken ct);

    Task UpdateUserStateAsync(
        string userId,
        bool enabled,
        string[] requiredActions,
        CancellationToken ct);

    Task SendExecuteActionsEmailAsync(
        string userId,
        string clientId,
        string redirectUri,
        string[] actions,
        CancellationToken ct);
}
