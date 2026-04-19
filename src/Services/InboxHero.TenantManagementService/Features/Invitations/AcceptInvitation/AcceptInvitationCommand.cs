namespace InboxHero.TenantManagementService.Features.Invitations.AcceptInvitation;

public sealed record AcceptInvitationCommand(string Token) : IRequest;

public sealed class AcceptInvitationHandler(
    TenantManagementDbContext db,
    IHttpClientFactory httpClientFactory,
    IOptions<KeycloakAdminOptions> keycloakOptions,
    ILogger<AcceptInvitationHandler> logger) : IRequestHandler<AcceptInvitationCommand>
{
    public async Task Handle(AcceptInvitationCommand request, CancellationToken ct)
    {
        // Hash the incoming token to match stored hash
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.Token)));
        
        var invitation = await db.Invitations
            .FirstOrDefaultAsync(i => i.Token == tokenHash, ct)
            ?? throw new NotFoundException("Invitation not found");

        invitation.Accept();

        var adminClient= httpClientFactory.CreateClient("keycloak-admin");
        var realm = keycloakOptions.Value.Realm;

        // Find user by email
        var usersResponse = await adminClient.GetAsync(
            $"/admin/realms/{realm}/users?email={Uri.EscapeDataString(invitation.InviteeEmail)}&exact=true", ct);
        usersResponse.EnsureSuccessStatusCode();
        var users = await usersResponse.Content.ReadFromJsonAsync<JsonElement[]>(ct) ?? [];
        
        if (users.Length == 0)
        {
            throw new NotFoundException("User not found in Keycloak");
        }

        var user = users[0];
        var userId = user.GetProperty("id").GetString()!;

        // Enable user
        logger.LogInformation("Enabling user {UserId} for email {Email}", userId, invitation.InviteeEmail);
        var enableResponse = await adminClient.PutAsJsonAsync(
            $"/admin/realms/{realm}/users/{userId}",
            new { enabled = true }, ct);
        enableResponse.EnsureSuccessStatusCode();

        // Resolve Keycloak group id by tenant name
        logger.LogInformation("Resolving Keycloak group for tenant {TenantId}", invitation.TenantId);
        var groupsResponse = await adminClient.GetAsync(
            $"/admin/realms/{realm}/groups?search={invitation.TenantId}&exact=true", ct);
        groupsResponse.EnsureSuccessStatusCode();
        var groups = await groupsResponse.Content.ReadFromJsonAsync<JsonElement[]>(ct) ?? [];
        
        if (groups.Length == 0)
        {
            throw new NotFoundException($"Tenant group {invitation.TenantId} not found in Keycloak");
        }

        var group = groups[0];
        var groupId = group.GetProperty("id").GetString()!;

        // Add user to group (using resolved Keycloak internal group id)
        logger.LogInformation("Adding user {UserId} to tenant group {TenantId} (Keycloak group id: {GroupId})", 
            userId, invitation.TenantId, groupId);
        var addToGroupResponse = await adminClient.PutAsync(
            $"/admin/realms/{realm}/users/{userId}/groups/{groupId}", null, ct);
        addToGroupResponse.EnsureSuccessStatusCode();

        // Upsert TenantMembership
        var membership = await db.TenantMemberships
            .FirstOrDefaultAsync(m => m.TenantId == invitation.TenantId && m.UserId == userId, ct);
        
        if (membership is null)
        {
            logger.LogInformation("Creating new membership for user {UserId} in tenant {TenantId}",
                userId, invitation.TenantId);

            // Inherit tenant name from an existing member of the same tenant
            var tenantName = await db.TenantMemberships
                .Where(m => m.TenantId == invitation.TenantId)
                .Select(m => m.Name)
                .FirstOrDefaultAsync(ct) ?? string.Empty;

            db.TenantMemberships.Add(
                TenantMembership.Create(invitation.TenantId, tenantName, userId, invitation.InviteeEmail, invitation.Roles));
        }
        else
        {
            logger.LogInformation("Updating existing membership for user {UserId} in tenant {TenantId}",
                userId, invitation.TenantId);
            membership.UpdateRoles(invitation.Roles);
        }

        await db.SaveChangesAsync(ct);

        logger.LogInformation("Invitation accepted. InvitationId={InvitationId}, UserId={UserId}, TenantId={TenantId}",
            invitation.Id, userId, invitation.TenantId);
    }
}
