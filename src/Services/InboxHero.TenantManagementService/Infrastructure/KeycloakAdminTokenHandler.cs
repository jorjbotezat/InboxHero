namespace InboxHero.TenantManagementService.Infrastructure;

/// <summary>
/// DelegatingHandler that automatically fetches and injects Keycloak admin access tokens
/// using OAuth2 Client Credentials grant. Token caching is handled by KeycloakAdminTokenCache (singleton).
/// </summary>
public sealed class KeycloakAdminTokenHandler : DelegatingHandler
{
    private readonly KeycloakAdminOptions _options;
    private readonly KeycloakAdminTokenCache _tokenCache;

    public KeycloakAdminTokenHandler(
        IOptions<KeycloakAdminOptions> options,
        KeycloakAdminTokenCache tokenCache)
    {
        _options = options.Value;
        _tokenCache = tokenCache;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken ct)
    {
        var token = await _tokenCache.GetOrRefreshTokenAsync(_options, ct);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await base.SendAsync(request, ct);
    }
}
