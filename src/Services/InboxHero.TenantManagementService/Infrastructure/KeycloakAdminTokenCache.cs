namespace InboxHero.TenantManagementService.Infrastructure;

/// <summary>
/// Singleton service that manages Keycloak admin token caching.
/// Separates token cache lifetime from the transient message handler lifetime.
/// </summary>
public sealed class KeycloakAdminTokenCache
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<KeycloakAdminTokenCache> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private string? _cachedToken;
    private DateTime _tokenExpiry = DateTime.MinValue;

    public KeycloakAdminTokenCache(
        IHttpClientFactory httpClientFactory,
        ILogger<KeycloakAdminTokenCache> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<string> GetOrRefreshTokenAsync(
        KeycloakAdminOptions options,
        CancellationToken ct)
    {
        // Fast path: return cached token if still valid (30-second buffer before expiry)
        if (_cachedToken != null && DateTime.UtcNow < _tokenExpiry.AddSeconds(-30))
        {
            return _cachedToken;
        }

        await _lock.WaitAsync(ct);
        try
        {
            // Double-check after acquiring lock
            if (_cachedToken != null && DateTime.UtcNow < _tokenExpiry.AddSeconds(-30))
            {
                return _cachedToken;
            }

            _logger.LogDebug("Fetching Keycloak admin token via Client Credentials grant. Realm={Realm}, ClientId={ClientId}",
                options.Realm, options.Resource);

            // Use a plain HTTP client (no auth) to fetch the token
            var tokenClient = _httpClientFactory.CreateClient("keycloak-token");
            var tokenEndpoint = $"{options.AuthServerUrl}/realms/{options.Realm}/protocol/openid-connect/token";

            var response = await tokenClient.PostAsync(
                tokenEndpoint,
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials",
                    ["client_id"] = options.Resource,
                    ["client_secret"] = options.Credentials.Secret
                }),
                ct);

            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            _cachedToken = json.GetProperty("access_token").GetString()
                ?? throw new InvalidOperationException("Token response missing access_token");

            var expiresIn = json.GetProperty("expires_in").GetInt32();
            _tokenExpiry = DateTime.UtcNow.AddSeconds(expiresIn);

            _logger.LogInformation("Keycloak admin token fetched successfully. ExpiresIn={ExpiresIn}s", expiresIn);

            return _cachedToken;
        }
        finally
        {
            _lock.Release();
        }
    }
}
