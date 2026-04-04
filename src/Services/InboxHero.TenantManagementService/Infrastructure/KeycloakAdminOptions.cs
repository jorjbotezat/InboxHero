using System.ComponentModel.DataAnnotations;

namespace InboxHero.TenantManagementService.Infrastructure;

/// <summary>
/// Configuration options for Keycloak Admin API client credentials.
/// </summary>
public sealed class KeycloakAdminOptions
{
    public const string SectionName = "KeycloakAdmin";

    [Required]
    public string AuthServerUrl { get; init; } = string.Empty;

    [Required]
    public string Realm { get; init; } = string.Empty;

    [Required]
    public string Resource { get; init; } = string.Empty;

    [Required]
    public CredentialsOptions Credentials { get; init; } = new();

    public sealed class CredentialsOptions
    {
        [Required]
        public string Secret { get; init; } = string.Empty;
    }
}
