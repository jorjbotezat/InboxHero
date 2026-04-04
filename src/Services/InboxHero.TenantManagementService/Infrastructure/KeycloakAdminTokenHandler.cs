using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace InboxHero.TenantManagementService.Infrastructure;

/// <summary>
/// DelegatingHandler that automatically fetches and injects Keycloak admin access tokens
/// using OAuth2 Client Credentials grant. Tokens are cached until near expiry.
/// </summary>
public sealed class KeycloakAdminTokenHandler : DelegatingHandler
{
    private readonly KeycloakAdminOptions _options;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<KeycloakAdminTokenHandler> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private string? _cachedToken;
    private DateTime _tokenExpiry = DateTime.MinValue;

    public KeycloakAdminTokenHandler(
        IOptions<KeycloakAdminOptions> options,
        IHttpClientFactory httpClientFactory,
        ILogger<KeycloakAdminTokenHandler> logger)
    {
        _options = options.Value;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken ct)
    {
        var token = await GetAdminTokenAsync(ct);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await base.SendAsync(request, ct);
    }

    private async Task<string> GetAdminTokenAsync(CancellationToken ct)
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
                _options.Realm, _options.Resource);

            // Use a plain HTTP client (no auth) to fetch the token
            var tokenClient = _httpClientFactory.CreateClient("keycloak-token");
            var tokenEndpoint = $"{_options.AuthServerUrl}/realms/{_options.Realm}/protocol/openid-connect/token";

            var response = await tokenClient.PostAsync(
                tokenEndpoint,
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials",
                    ["client_id"] = _options.Resource,
                    ["client_secret"] = _options.Credentials.Secret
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

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _lock.Dispose();
        }
        base.Dispose(disposing);
    }
}
