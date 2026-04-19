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
        var realmAccess = principal.FindFirst("realm_access")?.Value;
        if (string.IsNullOrWhiteSpace(realmAccess))
        {
            return Task.FromResult(principal);
        }

        RealmAccess? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<RealmAccess>(realmAccess, _jsonOptions);
        }
        catch (JsonException)
        {
            return Task.FromResult(principal);
        }

        if (parsed?.Roles is not { Length: > 0 })
        {
            return Task.FromResult(principal);
        }

        // Only create a new identity if we have roles to add that aren't already present
        var existingRoles = new HashSet<string>(
            principal.FindAll(ClaimTypes.Role).Select(c => c.Value),
            StringComparer.OrdinalIgnoreCase);

        var newRoles = parsed.Roles
            .Where(r => !existingRoles.Contains(r))
            .ToArray();

        if (newRoles.Length == 0)
        {
            return Task.FromResult(principal);
        }

        var sourceIdentity = principal.Identity as ClaimsIdentity;
        var clonedIdentity = new ClaimsIdentity(
            principal.Identity,
            newRoles.Select(r => new Claim(ClaimTypes.Role, r)),
            sourceIdentity?.AuthenticationType,
            sourceIdentity?.NameClaimType ?? ClaimTypes.Name,
            ClaimTypes.Role); // explicitly set so IsInRole() checks ClaimTypes.Role claims

        return Task.FromResult(new ClaimsPrincipal(clonedIdentity));
    }

    private sealed class RealmAccess
    {
        public string[]? Roles { get; set; }
    }
}
