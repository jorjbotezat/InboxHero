namespace InboxHero.Shared.Auth;

/// <summary>
/// Maps Keycloak realm roles from the nested <c>realm_access.roles</c> JWT claim
/// to standard <see cref="ClaimTypes.Role"/> claims so that
/// <c>User.IsInRole()</c> and <c>RequireRole()</c> work correctly.
/// </summary>
public sealed class KeycloakRolesClaimsTransformation : IClaimsTransformation
{
    private static readonly JsonSerializerOptions _jsonOptions =
        new() { PropertyNameCaseInsensitive = true };

    public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        var newRoles = new List<string>();

        // 1. Try standard Keycloak nested realm_access claim
        var realmAccess = principal.FindFirst("realm_access")?.Value;
        if (!string.IsNullOrWhiteSpace(realmAccess))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<RealmAccess>(realmAccess, _jsonOptions);
                if (parsed?.Roles != null)
                {
                    newRoles.AddRange(parsed.Roles);
                }
            }
            catch (JsonException) { /* Ignore invalid JSON */ }
        }

        // 2. Try flat 'realm_role' claim (added for backend-to-backend compatibility)
        var flatRoles = principal.FindAll("realm_role").Select(c => c.Value);
        newRoles.AddRange(flatRoles);

        if (newRoles.Count == 0)
        {
            return Task.FromResult(principal);
        }

        // Only add roles that aren't already present as ClaimTypes.Role
        var existingRoles = new HashSet<string>(
            principal.FindAll(ClaimTypes.Role).Select(c => c.Value),
            StringComparer.OrdinalIgnoreCase);

        var filteredRoles = newRoles
            .Where(r => !existingRoles.Contains(r))
            .Distinct()
            .Select(r => new Claim(ClaimTypes.Role, r))
            .ToArray();

        if (filteredRoles.Length == 0)
        {
            return Task.FromResult(principal);
        }

        // Add a new identity with the mapped roles instead of replacing the whole principal
        var appIdentity = new ClaimsIdentity(
            filteredRoles, 
            "KeycloakMapping", 
            ClaimTypes.Name, 
            ClaimTypes.Role);

        principal.AddIdentity(appIdentity);
        return Task.FromResult(principal);
    }

    private sealed class RealmAccess
    {
        public string[]? Roles { get; set; }
    }
}
