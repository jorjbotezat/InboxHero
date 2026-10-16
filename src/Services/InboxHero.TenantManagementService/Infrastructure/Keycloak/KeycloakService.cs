namespace InboxHero.TenantManagementService.Infrastructure.Keycloak;

public sealed class KeycloakService(
    IHttpClientFactory httpClientFactory,
    IOptions<KeycloakAdminOptions> options,
    ILogger<KeycloakService> logger) : IKeycloakService
{
    private readonly KeycloakAdminOptions _options = options.Value;

    private HttpClient CreateAdminClient() => httpClientFactory.CreateClient("keycloak-admin");

    public async Task<KeycloakUser> EnsureUserExistsByEmailAsync(string email, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        var existingUser = await GetUserByEmailAsync(email, ct);
        if (existingUser != null)
        {
            return existingUser;
        }

        var client = CreateAdminClient();
        var realm = _options.Realm;

        logger.LogInformation("Creating shadow user for {Email} in Keycloak realm {Realm}", email, realm);

        var payload = new
        {
            email,
            username = email,
            enabled = true,
            emailVerified = true,
            requiredActions = new[] { "UPDATE_PASSWORD" }
        };

        var response = await client.PostAsJsonAsync($"/admin/realms/{realm}/users", payload, ct);

        if (response.StatusCode != System.Net.HttpStatusCode.Conflict)
        {
            await EnsureSuccessWithDetailsAsync(response, "create-user", ct);
        }

        var createdUser = await GetUserByEmailAsync(email, ct);
        if (createdUser == null)
        {
            throw new InvalidOperationException($"Failed to retrieve Keycloak user after creation for email: {email}");
        }

        return createdUser;
    }

    public async Task<KeycloakUser?> GetUserByEmailAsync(string email, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        var client = CreateAdminClient();
        var realm = _options.Realm;

        var response = await client.GetAsync(
            $"/admin/realms/{realm}/users?email={Uri.EscapeDataString(email)}&exact=true", ct);
        await EnsureSuccessWithDetailsAsync(response, "get-user-by-email", ct);

        var users = await response.Content.ReadFromJsonAsync<JsonElement[]>(ct) ?? [];
        if (users.Length == 0)
        {
            return null;
        }

        return ParseKeycloakUser(users[0]);
    }

    public async Task<KeycloakUser?> GetUserByIdAsync(string userId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        var client = CreateAdminClient();
        var realm = _options.Realm;

        var response = await client.GetAsync($"/admin/realms/{realm}/users/{userId}", ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }

        await EnsureSuccessWithDetailsAsync(response, "get-user-by-id", ct);
        var element = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        return ParseKeycloakUser(element);
    }

    public async Task<bool> RequiresPasswordSetupAsync(string userId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        var user = await GetUserByIdAsync(userId, ct);
        if (user != null && user.RequiredActions.Contains("UPDATE_PASSWORD", StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        var client = CreateAdminClient();
        var realm = _options.Realm;

        var credsResponse = await client.GetAsync($"/admin/realms/{realm}/users/{userId}/credentials", ct);
        if (!credsResponse.IsSuccessStatusCode)
        {
            return true;
        }

        var credentials = await credsResponse.Content.ReadFromJsonAsync<JsonElement[]>(ct) ?? [];
        var hasPassword = credentials.Any(c =>
            c.TryGetProperty("type", out var t) &&
            string.Equals(t.GetString(), "password", StringComparison.OrdinalIgnoreCase));

        return !hasPassword;
    }

    public async Task SendExecuteActionsEmailAsync(
        string userId,
        string clientId,
        string redirectUri,
        IEnumerable<string> actions,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        ArgumentException.ThrowIfNullOrWhiteSpace(redirectUri);

        var client = CreateAdminClient();
        var realm = _options.Realm;

        var url = $"/admin/realms/{realm}/users/{userId}/execute-actions-email?client_id={Uri.EscapeDataString(clientId)}&redirect_uri={Uri.EscapeDataString(redirectUri)}";

        logger.LogInformation("Sending execute actions email to user {UserId}. ClientId={ClientId}, RedirectUri={RedirectUri}",
            userId, clientId, redirectUri);

        var response = await client.PutAsJsonAsync(url, actions.ToArray(), ct);
        await EnsureSuccessWithDetailsAsync(response, "execute-actions-email", ct);
    }

    public async Task EnsureTenantRoleGroupsAsync(Guid tenantId, IEnumerable<string> roles, CancellationToken ct = default)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        }

        var client = CreateAdminClient();
        var realm = _options.Realm;

        // 1. Ensure root `/tenants` group
        var tenantsGroupId = await EnsureRootTenantsGroupAsync(client, realm, ct);

        // 2. Ensure child `/tenants/{tenantId}` group
        var tenantGroupId = await EnsureChildGroupAsync(client, realm, tenantsGroupId, tenantId.ToString(), ct);

        // 3. Ensure leaf role groups `/tenants/{tenantId}/{role}`
        foreach (var role in roles)
        {
            if (!string.IsNullOrWhiteSpace(role))
            {
                await EnsureChildGroupAsync(client, realm, tenantGroupId, role, ct);
            }
        }
    }

    public async Task SetUserTenantRolesAsync(
        string userId,
        Guid tenantId,
        IEnumerable<string> roles,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        }

        var targetRoles = roles.Where(r => !string.IsNullOrWhiteSpace(r)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // 1. Ensure all target role groups exist in Keycloak
        await EnsureTenantRoleGroupsAsync(tenantId, targetRoles, ct);

        var client = CreateAdminClient();
        var realm = _options.Realm;

        // 2. Get user's current groups
        var userGroups = await GetUserGroupsAsync(client, realm, userId, ct);

        // 3. Find tenant root and tenant ID group
        var tenantsGroupId = await EnsureRootTenantsGroupAsync(client, realm, ct);
        var tenantGroupId = await EnsureChildGroupAsync(client, realm, tenantsGroupId, tenantId.ToString(), ct);

        // 4. Get all child role groups of this tenant
        var tenantRoleGroups = await GetGroupChildrenAsync(client, realm, tenantGroupId, ct);

        // 5. Remove user from existing tenant role groups that are not in target roles
        var tenantPrefix = $"/tenants/{tenantId}/";
        foreach (var userGroup in userGroups)
        {
            if (userGroup.Path.StartsWith(tenantPrefix, StringComparison.OrdinalIgnoreCase) ||
                tenantRoleGroups.Any(trg => trg.Id == userGroup.Id))
            {
                if (!targetRoles.Contains(userGroup.Name))
                {
                    logger.LogInformation("Removing user {UserId} from Keycloak group {GroupName} ({GroupId})",
                        userId, userGroup.Name, userGroup.Id);

                    var removeResponse = await client.DeleteAsync(
                        $"/admin/realms/{realm}/users/{userId}/groups/{userGroup.Id}", ct);
                    await EnsureSuccessWithDetailsAsync(removeResponse, $"remove-user-group-{userGroup.Name}", ct);
                }
            }
        }

        // 6. Add user to required target role groups
        foreach (var targetRole in targetRoles)
        {
            var roleGroup = tenantRoleGroups.FirstOrDefault(g => g.Name.Equals(targetRole, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"Keycloak role group '{targetRole}' not found for tenant {tenantId}");

            var isAlreadyMember = userGroups.Any(ug => ug.Id == roleGroup.Id);
            if (!isAlreadyMember)
            {
                logger.LogInformation("Adding user {UserId} to Keycloak group {GroupName} ({GroupId})",
                    userId, roleGroup.Name, roleGroup.Id);

                var addResponse = await client.PutAsync(
                    $"/admin/realms/{realm}/users/{userId}/groups/{roleGroup.Id}", null, ct);
                await EnsureSuccessWithDetailsAsync(addResponse, $"add-user-group-{roleGroup.Name}", ct);
            }
        }
    }

    public async Task RemoveUserFromTenantAsync(string userId, Guid tenantId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        }

        var client = CreateAdminClient();
        var realm = _options.Realm;

        var userGroups = await GetUserGroupsAsync(client, realm, userId, ct);
        var tenantPathPrefix = $"/tenants/{tenantId}";

        foreach (var group in userGroups)
        {
            if (group.Path.Equals(tenantPathPrefix, StringComparison.OrdinalIgnoreCase) ||
                group.Path.StartsWith(tenantPathPrefix + "/", StringComparison.OrdinalIgnoreCase))
            {
                logger.LogInformation("Removing user {UserId} from Keycloak tenant group {Path} ({GroupId})",
                    userId, group.Path, group.Id);

                var response = await client.DeleteAsync(
                    $"/admin/realms/{realm}/users/{userId}/groups/{group.Id}", ct);
                await EnsureSuccessWithDetailsAsync(response, $"remove-user-tenant-group-{group.Path}", ct);
            }
        }
    }

    private async Task<string> EnsureRootTenantsGroupAsync(HttpClient client, string realm, CancellationToken ct)
    {
        var groups = await GetGroupsAsync(client, realm, "tenants", ct);
        var root = groups.FirstOrDefault(g =>
            g.Name.Equals("tenants", StringComparison.OrdinalIgnoreCase) &&
            (g.Path.Equals("/tenants", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(g.Path)));

        if (root != null)
        {
            return root.Id;
        }

        var createResponse = await client.PostAsJsonAsync(
            $"/admin/realms/{realm}/groups", new { name = "tenants" }, ct);

        if (createResponse.StatusCode != System.Net.HttpStatusCode.Conflict)
        {
            await EnsureSuccessWithDetailsAsync(createResponse, "create-root-tenants-group", ct);
        }

        groups = await GetGroupsAsync(client, realm, "tenants", ct);
        root = groups.FirstOrDefault(g => g.Name.Equals("tenants", StringComparison.OrdinalIgnoreCase));

        return root?.Id ?? throw new InvalidOperationException("Failed to ensure /tenants root group in Keycloak");
    }

    private async Task<string> EnsureChildGroupAsync(
        HttpClient client,
        string realm,
        string parentGroupId,
        string childName,
        CancellationToken ct)
    {
        var children = await GetGroupChildrenAsync(client, realm, parentGroupId, ct, search: childName);
        var child = children.FirstOrDefault(c => c.Name.Equals(childName, StringComparison.OrdinalIgnoreCase));

        if (child != null)
        {
            return child.Id;
        }

        var createResponse = await client.PostAsJsonAsync(
            $"/admin/realms/{realm}/groups/{parentGroupId}/children", new { name = childName }, ct);

        if (createResponse.StatusCode != System.Net.HttpStatusCode.Conflict)
        {
            await EnsureSuccessWithDetailsAsync(createResponse, $"create-child-group-{childName}", ct);
        }

        children = await GetGroupChildrenAsync(client, realm, parentGroupId, ct, search: childName);
        child = children.FirstOrDefault(c => c.Name.Equals(childName, StringComparison.OrdinalIgnoreCase));

        return child?.Id ?? throw new InvalidOperationException($"Failed to ensure child group '{childName}' under parent {parentGroupId}");
    }

    private async Task<IReadOnlyList<KeycloakGroupRecord>> GetGroupsAsync(
        HttpClient client, string realm, string search, CancellationToken ct)
    {
        var response = await client.GetAsync(
            $"/admin/realms/{realm}/groups?search={Uri.EscapeDataString(search)}&exact=true", ct);
        await EnsureSuccessWithDetailsAsync(response, "get-groups", ct);

        var elements = await response.Content.ReadFromJsonAsync<JsonElement[]>(ct) ?? [];
        return elements.Select(ParseKeycloakGroup).ToList();
    }

    private async Task<IReadOnlyList<KeycloakGroupRecord>> GetGroupChildrenAsync(
        HttpClient client, string realm, string groupId, CancellationToken ct, string? search = null)
    {
        var query = string.IsNullOrWhiteSpace(search)
            ? "?max=100"
            : $"?search={Uri.EscapeDataString(search)}&exact=true&max=100";

        var response = await client.GetAsync(
            $"/admin/realms/{realm}/groups/{groupId}/children{query}", ct);
        await EnsureSuccessWithDetailsAsync(response, "get-group-children", ct);

        var elements = await response.Content.ReadFromJsonAsync<JsonElement[]>(ct) ?? [];
        return elements.Select(ParseKeycloakGroup).ToList();
    }

    private async Task<IReadOnlyList<KeycloakGroupRecord>> GetUserGroupsAsync(
        HttpClient client, string realm, string userId, CancellationToken ct)
    {
        var response = await client.GetAsync(
            $"/admin/realms/{realm}/users/{userId}/groups", ct);
        await EnsureSuccessWithDetailsAsync(response, "get-user-groups", ct);

        var elements = await response.Content.ReadFromJsonAsync<JsonElement[]>(ct) ?? [];
        return elements.Select(ParseKeycloakGroup).ToList();
    }

    private async Task EnsureSuccessWithDetailsAsync(
        HttpResponseMessage response,
        string operation,
        CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(ct);
            logger.LogError("Keycloak {Operation} failed with status {StatusCode}: {ErrorBody}",
                operation, (int)response.StatusCode, errorBody);
            throw new HttpRequestException(
                $"Keycloak {operation} failed with status {response.StatusCode} ({(int)response.StatusCode}): {errorBody}");
        }
    }

    private static KeycloakUser ParseKeycloakUser(JsonElement el)
    {
        var id = el.GetProperty("id").GetString()!;
        var email = el.TryGetProperty("email", out var e) ? e.GetString() ?? string.Empty : string.Empty;
        var username = el.TryGetProperty("username", out var u) ? u.GetString() ?? string.Empty : string.Empty;
        var enabled = el.TryGetProperty("enabled", out var en) && en.GetBoolean();
        var emailVerified = el.TryGetProperty("emailVerified", out var ev) && ev.GetBoolean();

        var requiredActions = new List<string>();
        if (el.TryGetProperty("requiredActions", out var ra) && ra.ValueKind == JsonValueKind.Array)
        {
            foreach (var action in ra.EnumerateArray())
            {
                var a = action.GetString();
                if (!string.IsNullOrEmpty(a))
                {
                    requiredActions.Add(a);
                }
            }
        }

        return new KeycloakUser(id, email, username, enabled, emailVerified, requiredActions);
    }

    private static KeycloakGroupRecord ParseKeycloakGroup(JsonElement el)
    {
        var id = el.GetProperty("id").GetString()!;
        var name = el.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty;
        var path = el.TryGetProperty("path", out var p) ? p.GetString() ?? string.Empty : string.Empty;
        return new KeycloakGroupRecord(id, name, path);
    }

    private sealed record KeycloakGroupRecord(string Id, string Name, string Path);
}
