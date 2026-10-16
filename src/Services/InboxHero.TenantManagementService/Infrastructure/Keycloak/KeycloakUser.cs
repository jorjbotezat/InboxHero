namespace InboxHero.TenantManagementService.Infrastructure.Keycloak;

public sealed record KeycloakUser(
    string Id,
    string Email,
    string Username,
    bool Enabled,
    bool EmailVerified,
    IReadOnlyList<string> RequiredActions);
