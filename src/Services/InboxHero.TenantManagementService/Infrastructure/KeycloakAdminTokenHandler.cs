namespace InboxHero.TenantManagementService.Infrastructure;

/// <summary>
/// DelegatingHandler that automatically fetches and injects Keycloak admin access tokens
/// using OAuth2 Client Credentials grant. Token caching is handled by KeycloakAdminTokenCache (singleton).
/// </summary>
public sealed class KeycloakAdminTokenHandler(
    IOptions<KeycloakAdminOptions> options,
    KeycloakAdminTokenCache tokenCache) : DelegatingHandler
{
    private readonly KeycloakAdminOptions _options = options.Value;
    private readonly KeycloakAdminTokenCache _tokenCache = tokenCache;

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var token = await _tokenCache.GetOrRefreshTokenAsync(_options, cancellationToken);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await base.SendAsync(request, cancellationToken);
    }
}
