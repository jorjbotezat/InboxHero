namespace InboxHero.TenantManagementService.Infrastructure;

/// <summary>Keycloak Admin API implementation for the <c>/tenants/{tenantId}/{role}</c> model.</summary>
public sealed class KeycloakTenantGroupAdministration(
    IHttpClientFactory httpClientFactory,
    IOptions<KeycloakAdminOptions> options,
    ILogger<KeycloakTenantGroupAdministration> logger) : IKeycloakTenantGroupAdministration
{
    private readonly string _realm = options.Value.Realm;

    public async Task EnsureRoleGroupsAsync(Guid tenantId, IReadOnlyCollection<string> roles, CancellationToken ct)
    {
        var canonicalRoles = KeycloakTenantGroupPaths.CanonicalizeRoles(roles);
        var client = httpClientFactory.CreateClient("keycloak-admin");
        var tenantsGroup = await EnsureChildGroupAsync(
            client, null, KeycloakTenantGroupPaths.TenantsParentName, "/tenants", ct);
        var tenantGroup = await EnsureChildGroupAsync(
            client, tenantsGroup.Id, tenantId.ToString("D"), KeycloakTenantGroupPaths.TenantPath(tenantId), ct);

        foreach (var role in canonicalRoles)
        {
            await EnsureChildGroupAsync(
                client, tenantGroup.Id, role, KeycloakTenantGroupPaths.RolePath(tenantId, role), ct);
        }
    }

    public async Task<IReadOnlyList<string>> GetUserTenantRoleGroupsAsync(string userId, Guid tenantId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        var client = httpClientFactory.CreateClient("keycloak-admin");
        return (await GetUserGroupsAsync(client, userId, ct))
            .Where(group => TryGetRoleForTenant(group.Path, tenantId, out _))
            .Select(group => GetRoleForTenant(group.Path, tenantId))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<KeycloakTenantRoleMembershipChange> ReplaceUserTenantRoleGroupsAsync(
        string userId, Guid tenantId, IReadOnlyCollection<string> roles, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        var desiredRoles = KeycloakTenantGroupPaths.CanonicalizeRoles(roles);
        var client = httpClientFactory.CreateClient("keycloak-admin");
        var existingGroups = await GetUserGroupsAsync(client, userId, ct);
        var currentGroups = existingGroups
            .Where(group => TryGetRoleForTenant(group.Path, tenantId, out _))
            .ToArray();
        var previousRoles = currentGroups
            .Select(group => GetRoleForTenant(group.Path, tenantId))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        try
        {
            await EnsureRoleGroupsAsync(tenantId, desiredRoles, ct);
            var desiredPaths = desiredRoles
                .Select(role => KeycloakTenantGroupPaths.RolePath(tenantId, role))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var desiredGroups = await GetTenantRoleGroupsAsync(client, tenantId, desiredRoles, ct);
            foreach (var group in desiredGroups.Where(group =>
                         !currentGroups.Any(current => current.Id == group.Id)))
            {
                await AddUserToGroupAsync(client, userId, group.Id, ct);
            }

            foreach (var group in currentGroups.Where(group => group.Path is null || !desiredPaths.Contains(group.Path)))
            {
                await RemoveUserFromGroupAsync(client, userId, group.Id, ct);
            }

            return new KeycloakTenantRoleMembershipChange(previousRoles);
        }
        catch (Exception changeException)
        {
            logger.LogError(changeException,
                "Keycloak tenant role replacement failed for user {UserId}, tenant {TenantId}; restoring prior roles.",
                userId, tenantId);

            try
            {
                using var compensationTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await RestoreRolesAsync(client, userId, tenantId, previousRoles, compensationTimeout.Token);
            }
            catch (Exception compensationException)
            {
                logger.LogCritical(compensationException,
                    "Keycloak role restoration also failed for user {UserId}, tenant {TenantId}.",
                    userId, tenantId);
                throw new AggregateException(changeException, compensationException);
            }

            throw;
        }
    }

    public Task<KeycloakTenantRoleMembershipChange> RemoveUserTenantRoleGroupsAsync(
        string userId, Guid tenantId, CancellationToken ct) =>
        ReplaceUserTenantRoleGroupsAsync(userId, tenantId, [], ct);

    private async Task RestoreRolesAsync(
        HttpClient client, string userId, Guid tenantId, IReadOnlyCollection<string> roles, CancellationToken ct)
    {
        var groups = await GetUserGroupsAsync(client, userId, ct);
        foreach (var group in groups.Where(group => TryGetRoleForTenant(group.Path, tenantId, out _)))
        {
            await RemoveUserFromGroupAsync(client, userId, group.Id, ct);
        }

        await EnsureRoleGroupsAsync(tenantId, roles, ct);
        foreach (var group in await GetTenantRoleGroupsAsync(client, tenantId, roles, ct))
        {
            await AddUserToGroupAsync(client, userId, group.Id, ct);
        }
    }

    private async Task<IReadOnlyList<KeycloakGroup>> GetTenantRoleGroupsAsync(
        HttpClient client, Guid tenantId, IReadOnlyCollection<string> roles, CancellationToken ct)
    {
        if (roles.Count == 0)
        {
            return [];
        }

        var tenantGroup = await FindChildGroupAsync(
            client,
            await GetTenantParentGroupIdAsync(client, ct),
            tenantId.ToString("D"),
            KeycloakTenantGroupPaths.TenantPath(tenantId),
            ct)
            ?? throw new InvalidOperationException($"Keycloak tenant group '{tenantId:D}' was not found after provisioning.");

        var groups = new List<KeycloakGroup>();
        foreach (var role in roles)
        {
            groups.Add(await FindChildGroupAsync(
                client, tenantGroup.Id, role, KeycloakTenantGroupPaths.RolePath(tenantId, role), ct)
                ?? throw new InvalidOperationException($"Keycloak role group '{KeycloakTenantGroupPaths.RolePath(tenantId, role)}' was not found after provisioning."));
        }

        return groups;
    }

    private async Task<string> GetTenantParentGroupIdAsync(HttpClient client, CancellationToken ct) =>
        (await FindTopLevelGroupAsync(
             client, KeycloakTenantGroupPaths.TenantsParentName, "/tenants", ct)
         ?? throw new InvalidOperationException("Keycloak 'tenants' group was not found after provisioning.")).Id;

    private async Task<KeycloakGroup> EnsureChildGroupAsync(
        HttpClient client, string? parentId, string name, string expectedPath, CancellationToken ct)
    {
        var existing = parentId is null
            ? await FindTopLevelGroupAsync(client, name, expectedPath, ct)
            : await FindChildGroupAsync(client, parentId, name, expectedPath, ct);
        if (existing is not null)
        {
            return existing;
        }

        var endpoint = parentId is null
            ? $"/admin/realms/{_realm}/groups"
            : $"/admin/realms/{_realm}/groups/{parentId}/children";

        // A different service instance can create the group between our lookup and POST.
        // A 409 is therefore retried as a read, rather than treated as a provisioning failure.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var response = await client.PostAsJsonAsync(endpoint, new { name }, ct);
            if (!response.IsSuccessStatusCode && response.StatusCode != System.Net.HttpStatusCode.Conflict)
            {
                response.EnsureSuccessStatusCode();
            }

            var createdOrConcurrent = parentId is null
                ? await FindTopLevelGroupAsync(client, name, expectedPath, ct)
                : await FindChildGroupAsync(client, parentId, name, expectedPath, ct);
            if (createdOrConcurrent is not null)
            {
                return createdOrConcurrent;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(25 * (attempt + 1)), ct);
        }

        throw new InvalidOperationException($"Keycloak group '{expectedPath}' was not found after create or concurrent-create retry.");
    }

    private async Task<KeycloakGroup?> FindTopLevelGroupAsync(
        HttpClient client, string name, string expectedPath, CancellationToken ct)
    {
        using var response = await client.GetAsync(
            $"/admin/realms/{_realm}/groups?search={Uri.EscapeDataString(name)}&exact=true", ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<KeycloakGroup[]>(ct) ?? [])
            .FirstOrDefault(group =>
                string.Equals(group.Name, name, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(group.Path, expectedPath, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<KeycloakGroup?> FindChildGroupAsync(
        HttpClient client, string parentId, string name, string expectedPath, CancellationToken ct)
    {
        using var response = await client.GetAsync(
            $"/admin/realms/{_realm}/groups/{parentId}/children?search={Uri.EscapeDataString(name)}&exact=true", ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<KeycloakGroup[]>(ct) ?? [])
            .FirstOrDefault(group =>
                string.Equals(group.Name, name, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(group.Path, expectedPath, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<IReadOnlyList<KeycloakGroup>> GetUserGroupsAsync(HttpClient client, string userId, CancellationToken ct)
    {
        using var response = await client.GetAsync(
            $"/admin/realms/{_realm}/users/{Uri.EscapeDataString(userId)}/groups?briefRepresentation=false", ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<KeycloakGroup[]>(ct) ?? [];
    }

    private async Task AddUserToGroupAsync(HttpClient client, string userId, string groupId, CancellationToken ct)
    {
        using var response = await client.PutAsync(
            $"/admin/realms/{_realm}/users/{Uri.EscapeDataString(userId)}/groups/{groupId}", null, ct);
        response.EnsureSuccessStatusCode();
    }

    private async Task RemoveUserFromGroupAsync(HttpClient client, string userId, string groupId, CancellationToken ct)
    {
        using var response = await client.DeleteAsync(
            $"/admin/realms/{_realm}/users/{Uri.EscapeDataString(userId)}/groups/{groupId}", ct);
        response.EnsureSuccessStatusCode();
    }

    private static bool TryGetRoleForTenant(string? path, Guid tenantId, out string role)
    {
        role = string.Empty;
        if (path is null)
        {
            return false;
        }

        var expectedPrefix = $"{KeycloakTenantGroupPaths.TenantPath(tenantId)}/";
        if (!path.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var candidate = path[expectedPrefix.Length..];
        if (candidate.Contains('/'))
        {
            return false;
        }

        try
        {
            role = KeycloakTenantGroupPaths.CanonicalizeRole(candidate);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static string GetRoleForTenant(string? path, Guid tenantId)
    {
        if (!TryGetRoleForTenant(path, tenantId, out var role))
        {
            throw new InvalidOperationException($"'{path}' is not a role group for tenant '{tenantId:D}'.");
        }

        return role;
    }

    private sealed record KeycloakGroup(string Id, string Name, string? Path);
}
