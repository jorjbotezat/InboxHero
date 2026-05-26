using System.Text.Json.Nodes;

namespace InboxHero.TenantManagementService.Infrastructure.Keycloak;

public sealed class KeycloakService(
    IHttpClientFactory httpClientFactory,
    IOptions<KeycloakAdminOptions> keycloakOptions) : IKeycloakService
{
    private readonly string _realm = keycloakOptions.Value.Realm;

    public async Task<KeycloakUser> GetUserByEmailAsync(
        string email,
        CancellationToken ct)
    {
        var users = await GetUsersByEmailAsync(email, ct);
        if (users.Length == 0)
        {
            throw new NotFoundException("User not found in Keycloak");
        }

        return KeycloakUser.From(users[0]);
    }

    public async Task<KeycloakUser> GetUserByIdAsync(
        string userId,
        CancellationToken ct)
    {
        var adminClient = CreateAdminClient();
        var userResponse = await adminClient.GetAsync(
            $"/admin/realms/{_realm}/users/{userId}",
            ct);

        if (userResponse.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            throw new NotFoundException("User not found in Keycloak");
        }

        userResponse.EnsureSuccessStatusCode();
        var user = await userResponse.Content.ReadFromJsonAsync<JsonElement>(ct);

        return KeycloakUser.From(user);
    }

    public async Task<KeycloakUser> EnsureUserExistsByEmailAsync(
        string email,
        CancellationToken ct)
    {
        var users = await GetUsersByEmailAsync(email, ct);
        if (users.Length > 0)
        {
            return KeycloakUser.From(users[0]);
        }

        var adminClient = CreateAdminClient();
        var createResponse = await adminClient.PostAsJsonAsync(
            $"/admin/realms/{_realm}/users",
            new
            {
                username = email,
                email,
                enabled = false,
                emailVerified = false
            },
            ct);
        createResponse.EnsureSuccessStatusCode();

        return await GetUserByEmailAsync(email, ct);
    }

    public async Task<bool> RequiresPasswordSetupAsync(
        string userId,
        CancellationToken ct)
    {
        var adminClient = CreateAdminClient();
        var credentialsResponse = await adminClient.GetAsync(
            $"/admin/realms/{_realm}/users/{userId}/credentials",
            ct);
        credentialsResponse.EnsureSuccessStatusCode();

        var credentials = await credentialsResponse.Content.ReadFromJsonAsync<JsonElement[]>(ct) ?? [];

        var hasPermanentPassword = credentials.Any(credential =>
            credential.TryGetProperty("type", out var type) &&
            string.Equals(type.GetString(), "password", StringComparison.OrdinalIgnoreCase) &&
            (!credential.TryGetProperty("temporary", out var temporary) || !temporary.GetBoolean()));

        return !hasPermanentPassword;
    }

    public async Task<string> GetTenantGroupIdAsync(
        Guid tenantId,
        CancellationToken ct)
    {
        var adminClient = CreateAdminClient();
        var groupsResponse = await adminClient.GetAsync(
            $"/admin/realms/{_realm}/groups?search={tenantId}&exact=true",
            ct);
        groupsResponse.EnsureSuccessStatusCode();

        var groups = await groupsResponse.Content.ReadFromJsonAsync<JsonElement[]>(ct) ?? [];
        if (groups.Length == 0)
        {
            throw new NotFoundException($"Tenant group {tenantId} not found in Keycloak");
        }

        return groups[0].GetProperty("id").GetString()!;
    }

    public async Task<bool> IsUserInGroupAsync(
        string userId,
        string groupId,
        CancellationToken ct)
    {
        var adminClient = CreateAdminClient();
        var userGroupsResponse = await adminClient.GetAsync(
            $"/admin/realms/{_realm}/users/{userId}/groups",
            ct);
        userGroupsResponse.EnsureSuccessStatusCode();

        var userGroups = await userGroupsResponse.Content.ReadFromJsonAsync<JsonElement[]>(ct) ?? [];
        return userGroups.Any(group =>
            group.TryGetProperty("id", out var id) &&
            id.GetString() == groupId);
    }

    public async Task AddUserToGroupAsync(
        string userId,
        string groupId,
        CancellationToken ct)
    {
        var adminClient = CreateAdminClient();
        var addToGroupResponse = await adminClient.PutAsync(
            $"/admin/realms/{_realm}/users/{userId}/groups/{groupId}",
            null,
            ct);
        addToGroupResponse.EnsureSuccessStatusCode();
    }

    public async Task RemoveUserFromGroupAsync(
        string userId,
        string groupId,
        CancellationToken ct)
    {
        var adminClient = CreateAdminClient();
        var removeFromGroupResponse = await adminClient.DeleteAsync(
            $"/admin/realms/{_realm}/users/{userId}/groups/{groupId}",
            ct);
        removeFromGroupResponse.EnsureSuccessStatusCode();
    }

    public async Task UpdateUserAttributesAsync(
        string userId,
        Dictionary<string, string[]> attributes,
        CancellationToken ct)
    {
        var user = await GetUserByIdAsync(userId, ct);
        await UpdateUserAsync(user, attributes: attributes, ct: ct);
    }

    public async Task UpdateMembershipAttributesAsync(
        string userId,
        IReadOnlyCollection<TenantMembership> memberships,
        CancellationToken ct)
    {
        var user = await GetUserByIdAsync(userId, ct);
        var attributes = MembershipAttributesBuilder.MergeMembershipAttributes(user, memberships);
        await UpdateUserAsync(user, attributes: attributes, ct: ct);
    }

    public async Task UpdateUserStateAsync(
        string userId,
        bool enabled,
        string[] requiredActions,
        CancellationToken ct)
    {
        var user = await GetUserByIdAsync(userId, ct);
        await UpdateUserAsync(user, enabled: enabled, requiredActions: requiredActions, ct: ct);
    }

    public async Task SendExecuteActionsEmailAsync(
        string userId,
        string clientId,
        string redirectUri,
        string[] actions,
        CancellationToken ct)
    {
        var adminClient = CreateAdminClient();
        var url = $"/admin/realms/{_realm}/users/{userId}/execute-actions-email?client_id={Uri.EscapeDataString(clientId)}&redirect_uri={Uri.EscapeDataString(redirectUri)}";
        var executeActionsResponse = await adminClient.PutAsJsonAsync(url, actions, ct);
        
        if (!executeActionsResponse.IsSuccessStatusCode)
        {
            var errorContent = await executeActionsResponse.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException(
                $"Failed to send execute actions email to Keycloak. Status: {executeActionsResponse.StatusCode}, Reason: {executeActionsResponse.ReasonPhrase}, URL: {url}, Response: {errorContent}");
        }
    }

    private async Task<JsonElement[]> GetUsersByEmailAsync(
        string email,
        CancellationToken ct)
    {
        var adminClient = CreateAdminClient();
        var usersResponse = await adminClient.GetAsync(
            $"/admin/realms/{_realm}/users?email={Uri.EscapeDataString(email)}&exact=true",
            ct);
        usersResponse.EnsureSuccessStatusCode();

        return await usersResponse.Content.ReadFromJsonAsync<JsonElement[]>(ct) ?? [];
    }

    private async Task UpdateUserAsync(
        KeycloakUser user,
        Dictionary<string, string[]>? attributes = null,
        bool? enabled = null,
        string[]? requiredActions = null,
        CancellationToken ct = default)
    {
        var adminClient = CreateAdminClient();
        var representation = user.Representation.DeepClone() as JsonObject
            ?? throw new InvalidOperationException("Failed to clone Keycloak user representation.");

        representation["attributes"] = JsonSerializer.SerializeToNode(attributes ?? user.Attributes);
        representation["enabled"] = enabled ?? user.Enabled;
        representation["requiredActions"] = JsonSerializer.SerializeToNode(requiredActions ?? user.RequiredActions);

        var updateUserResponse = await adminClient.PutAsJsonAsync(
            $"/admin/realms/{_realm}/users/{user.Id}",
            representation,
            ct);
        updateUserResponse.EnsureSuccessStatusCode();
    }

    private HttpClient CreateAdminClient() => httpClientFactory.CreateClient("keycloak-admin");
}
