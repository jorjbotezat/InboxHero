namespace InboxHero.TenantManagementService.Infrastructure;

/// <summary>Serializes Keycloak shadow-user provisioning for one realm-normalized email across all tenants.</summary>
public interface IKeycloakShadowUserProvisioningLock
{
    Task<IAsyncDisposable> AcquireAsync(string realm, string normalizedEmail, CancellationToken ct);
}
