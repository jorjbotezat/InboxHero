namespace InboxHero.TenantManagementService.Domain;

/// <summary>
/// Represents a user's membership in a tenant with associated roles.
/// UserId is the Keycloak sub claim.
/// </summary>
public sealed class TenantMembership
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid TenantId { get; init; }
    public string UserId { get; init; } = string.Empty;  // Keycloak sub
    public string UserEmail { get; init; } = string.Empty;
    public string[] Roles { get; set; } = [];
}
