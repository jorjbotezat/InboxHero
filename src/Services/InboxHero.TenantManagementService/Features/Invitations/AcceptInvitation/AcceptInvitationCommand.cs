namespace InboxHero.TenantManagementService.Features.Invitations.AcceptInvitation;

public sealed record AcceptInvitationCommand(string Token) : IRequest;

public sealed class AcceptInvitationHandler(
    TenantManagementDbContext db,
    IHttpClientFactory httpClientFactory,
    IOptions<KeycloakAdminOptions> keycloakOptions,
    IKeycloakTenantGroupAdministration tenantGroups,
    ITenantMembershipOperationLock membershipLocks,
    ILogger<AcceptInvitationHandler> logger) : IRequestHandler<AcceptInvitationCommand>
{
    public async Task Handle(AcceptInvitationCommand request, CancellationToken ct)
    {
        // Hash the incoming token to match stored hash
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.Token)));
        
        var invitation = await db.Invitations
            .FirstOrDefaultAsync(i => i.Token == tokenHash, ct)
            ?? throw new NotFoundException("Invitation not found");

        // Non-mutating domain guard: must run before any Keycloak account or group mutation.
        invitation.EnsureCanBeAccepted();

        // Validate before locating or enabling an account. Keycloak group provisioning must never accept arbitrary roles.
        IReadOnlyList<string> roles;
        try
        {
            roles = KeycloakTenantGroupPaths.CanonicalizeRoles(invitation.Roles);
        }
        catch (ArgumentException ex)
        {
            throw new InboxHero.Shared.Exceptions.ValidationException("Roles", ex.Message);
        }
        if (roles.Count == 0)
        {
            throw new InboxHero.Shared.Exceptions.ValidationException("Roles", "An invitation must grant at least one tenant role.");
        }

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
        var wasEnabled = user.TryGetProperty("enabled", out var enabled) && enabled.GetBoolean();

        await using var membershipLock = await membershipLocks.AcquireAsync(invitation.TenantId, userId, ct);
        // The enabled state can change while waiting for the cross-instance membership lock.
        using var refreshedUsersResponse = await adminClient.GetAsync(
            $"/admin/realms/{realm}/users?email={Uri.EscapeDataString(invitation.InviteeEmail)}&exact=true", ct);
        refreshedUsersResponse.EnsureSuccessStatusCode();
        var refreshedUser = (await refreshedUsersResponse.Content.ReadFromJsonAsync<JsonElement[]>(ct) ?? [])
            .FirstOrDefault(candidate => candidate.GetProperty("id").GetString() == userId);
        if (refreshedUser.ValueKind == JsonValueKind.Undefined)
        {
            throw new NotFoundException("User not found in Keycloak");
        }
        wasEnabled = refreshedUser.TryGetProperty("enabled", out enabled) && enabled.GetBoolean();
        // The initial query happened before the cross-instance lock. Detach it so EF cannot
        // return that stale tracked entity after a different request consumes the invitation.
        db.Entry(invitation).State = EntityState.Detached;
        invitation = await db.Invitations
            .FirstOrDefaultAsync(i => i.Token == tokenHash, ct)
            ?? throw new NotFoundException("Invitation not found");
        invitation.EnsureCanBeAccepted();

        // Revalidate persisted invitation data while holding the lock, before any Keycloak mutation.
        try
        {
            roles = KeycloakTenantGroupPaths.CanonicalizeRoles(invitation.Roles);
        }
        catch (ArgumentException ex)
        {
            throw new InboxHero.Shared.Exceptions.ValidationException("Roles", ex.Message);
        }
        if (roles.Count == 0)
        {
            throw new InboxHero.Shared.Exceptions.ValidationException("Roles", "An invitation must grant at least one tenant role.");
        }

        var enabledByThisAcceptance = !wasEnabled;
        KeycloakTenantRoleMembershipChange? keycloakChange = null;
        try
        {
            if (enabledByThisAcceptance)
            {
                logger.LogInformation("Enabling user {UserId} for email {Email}", userId, invitation.InviteeEmail);
                await SetUserEnabledAsync(adminClient, realm, userId, true, ct);
            }

            var tenant = await db.Tenants
                .Include(t => t.Memberships)
                .FirstOrDefaultAsync(t => t.Id == invitation.TenantId, ct)
                ?? throw new NotFoundException($"Tenant {invitation.TenantId} not found");

            var existingMembership = tenant.Memberships.FirstOrDefault(m => m.UserId == userId);

            // This changes only /tenants/{tenantId}/* leaf groups, preserving every other tenant.
            keycloakChange = await tenantGroups.ReplaceUserTenantRoleGroupsAsync(
                userId, invitation.TenantId, roles, ct);

            // This can still fail after the earlier guard (for example, expiry at the boundary).
            // It remains inside the compensation scope for all Keycloak mutations above.
            invitation.Accept();
            if (existingMembership is null)
            {
                logger.LogInformation("Creating new membership for user {UserId} in tenant {TenantId}",
                    userId, invitation.TenantId);
                tenant.AddMembership(userId, invitation.InviteeEmail, roles);
            }
            else
            {
                logger.LogInformation("Updating existing membership for user {UserId} in tenant {TenantId}",
                    userId, invitation.TenantId);
                tenant.UpdateMembershipRoles(userId, roles);
            }

            await db.SaveChangesAsync(ct);
        }
        catch (Exception acceptanceException)
        {
            logger.LogError(acceptanceException,
                "Invitation acceptance failed after Keycloak mutation; restoring Keycloak state. InvitationId={InvitationId}, UserId={UserId}, TenantId={TenantId}",
                invitation.Id, userId, invitation.TenantId);
            using var compensationTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await CompensateKeycloakStateOrThrowAsync(
                adminClient, realm, userId, invitation.TenantId, keycloakChange,
                wasEnabled, enabledByThisAcceptance, acceptanceException, compensationTimeout.Token);
            throw new InvalidOperationException("Keycloak compensation returned unexpectedly.");
        }

        logger.LogInformation("Invitation accepted. InvitationId={InvitationId}, UserId={UserId}, TenantId={TenantId}",
            invitation.Id, userId, invitation.TenantId);
    }

    private static async Task SetUserEnabledAsync(
        HttpClient adminClient, string realm, string userId, bool enabled, CancellationToken ct)
    {
        using var response = await adminClient.PutAsJsonAsync(
            $"/admin/realms/{realm}/users/{Uri.EscapeDataString(userId)}",
            new { enabled }, ct);
        response.EnsureSuccessStatusCode();
    }

    private async Task CompensateKeycloakStateOrThrowAsync(
        HttpClient adminClient,
        string realm,
        string userId,
        Guid tenantId,
        KeycloakTenantRoleMembershipChange? keycloakChange,
        bool wasEnabled,
        bool enabledByThisAcceptance,
        Exception originalException,
        CancellationToken ct)
    {
        var failures = new List<Exception> { originalException };
        if (keycloakChange is not null)
        {
            try
            {
                await tenantGroups.ReplaceUserTenantRoleGroupsAsync(
                    userId, tenantId, keycloakChange.PreviousRoles, ct);
            }
            catch (Exception compensationException)
            {
                logger.LogCritical(compensationException,
                    "Restoring Keycloak tenant role groups failed after invitation acceptance failure. UserId={UserId}, TenantId={TenantId}",
                    userId, tenantId);
                failures.Add(compensationException);
            }
        }

        if (enabledByThisAcceptance)
        {
            try
            {
                await SetUserEnabledAsync(adminClient, realm, userId, wasEnabled, ct);
            }
            catch (Exception compensationException)
            {
                logger.LogCritical(compensationException,
                    "Restoring the Keycloak enabled state failed after invitation acceptance failure. UserId={UserId}",
                    userId);
                failures.Add(compensationException);
            }
        }

        if (failures.Count > 1)
        {
            throw new AggregateException(failures);
        }

        throw originalException;
    }
}
