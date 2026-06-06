using InboxHero.TenantManagementService.Features.Invitations;
using InboxHero.TenantManagementService.Features.Invitations.Services;

namespace InboxHero.TenantManagementService.Features.Invitations.AcceptInvitation;

public sealed record AcceptInvitationCommand(string? Token, string? CompletionToken, string? AuthenticatedUserId) : IRequest;

public sealed class AcceptInvitationHandler(
    TenantManagementDbContext db,
    IInvitationLookup invitationLookup,
    IKeycloakService keycloakService,
    ILogger<AcceptInvitationHandler> logger) : IRequestHandler<AcceptInvitationCommand>
{
    public async Task Handle(AcceptInvitationCommand request, CancellationToken ct)
    {
        // 1. Fetch invitation without lock to do initial validation
        var invitation = await GetInvitationAsync(request, ct);
        var user = await GetInvitedUserAsync(invitation, ct);

        await ValidateAcceptanceAsync(request, invitation, user, ct);

        // 2. Fetch membership context & keycloak group info
        logger.LogInformation("Resolving Keycloak group for tenant {TenantId}", invitation.TenantId);
        var groupId = await keycloakService.GetTenantGroupIdAsync(invitation.TenantId, ct);
        var wasAlreadyInGroup = await keycloakService.IsUserInGroupAsync(user.Id, groupId, ct);

        // 3. Prepare memberships list for Keycloak attribute updates
        var otherMemberships = await db.TenantMemberships
            .AsNoTracking()
            .Where(membership => membership.UserId == user.Id && membership.TenantId != invitation.TenantId)
            .ToListAsync(ct);

        var currentMembershipForAttributes = TenantMembership.Create(invitation.TenantId, user.Id, invitation.InviteeEmail, invitation.Roles);
        var allMembershipsForAttributes = new List<TenantMembership>(otherMemberships) { currentMembershipForAttributes };

        // 4. Perform Keycloak Mutating Operations (outside DB transaction)
        logger.LogInformation("Adding user {UserId} to tenant group {TenantId} (Keycloak group id: {GroupId})",
            user.Id, invitation.TenantId, groupId);
        
        await keycloakService.AddUserToGroupAsync(user.Id, groupId, ct);

        try
        {
            await keycloakService.UpdateMembershipAttributesAsync(user.Id, allMembershipsForAttributes, ct);
        }
        catch
        {
            // Compensation if update membership attributes fails
            await keycloakService.RemoveUserFromGroupAsync(user.Id, groupId, ct);
            throw;
        }

        // 5. Database Save Stage: Start brief database transaction
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            // Re-query invitation WITH ROWLOCK, UPDLOCK to check for concurrency
            var invitationForUpdate = await GetInvitationForUpdateAsync(request, ct);
            invitationForUpdate.EnsureCanBeAccepted();

            var tenant = await db.Tenants
                .Include(t => t.Memberships)
                .FirstOrDefaultAsync(t => t.Id == invitationForUpdate.TenantId, ct)
                ?? throw new NotFoundException($"Tenant {invitationForUpdate.TenantId} not found");

            var existingMembership = tenant.Memberships.FirstOrDefault(m => m.UserId == user.Id);

            if (existingMembership is null)
            {
                logger.LogInformation("Creating new membership for user {UserId} in tenant {TenantId}",
                    user.Id, invitationForUpdate.TenantId);
                var newMembership = tenant.AddMembership(user.Id, invitationForUpdate.InviteeEmail, invitationForUpdate.Roles);
                db.TenantMemberships.Add(newMembership);
            }
            else
            {
                logger.LogInformation("Updating existing membership for user {UserId} in tenant {TenantId}",
                    user.Id, invitationForUpdate.TenantId);
                tenant.UpdateMembershipRoles(user.Id, invitationForUpdate.Roles);
            }

            invitationForUpdate.Accept();
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch
        {
            // Compensation for database transaction failure
            await RollbackAsync(
                user.Id,
                groupId,
                !wasAlreadyInGroup,
                user.Attributes,
                ct);
            db.ChangeTracker.Clear();
            throw;
        }

        logger.LogInformation("Invitation accepted. InvitationId={InvitationId}, UserId={UserId}, TenantId={TenantId}",
            invitation.Id, user.Id, invitation.TenantId);
    }

    private async Task<Invitation> GetInvitationAsync(
        AcceptInvitationCommand request,
        CancellationToken ct)
    {
        Invitation invitation;

        if (string.IsNullOrWhiteSpace(request.AuthenticatedUserId))
        {
            if (!string.IsNullOrWhiteSpace(request.Token))
            {
                throw new BadRequestException("Hosted invitation acceptance requires the hosted completion token only.");
            }

            invitation = await invitationLookup.GetInvitationByCompletionTokenAsync(
                request.CompletionToken ?? string.Empty,
                ct);
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(request.CompletionToken))
            {
                throw new BadRequestException("Authenticated invitation acceptance requires the original invitation token only.");
            }

            invitation = await invitationLookup.GetInvitationByTokenAsync(
                request.Token ?? string.Empty,
                ct);
        }

        invitation.EnsureCanBeAccepted();
        return invitation;
    }

    private async Task<Invitation> GetInvitationForUpdateAsync(
        AcceptInvitationCommand request,
        CancellationToken ct)
    {
        Invitation invitation;

        if (string.IsNullOrWhiteSpace(request.AuthenticatedUserId))
        {
            invitation = await invitationLookup.GetInvitationByCompletionTokenForUpdateAsync(
                request.CompletionToken ?? string.Empty,
                ct);
        }
        else
        {
            invitation = await invitationLookup.GetInvitationByTokenForUpdateAsync(
                request.Token ?? string.Empty,
                ct);
        }

        return invitation;
    }

    private async Task<KeycloakUser> GetInvitedUserAsync(
        Invitation invitation,
        CancellationToken ct)
    {
        return await keycloakService.GetUserByEmailAsync(
            invitation.InviteeEmail,
            ct);
    }

    private async Task ValidateAcceptanceAsync(
        AcceptInvitationCommand request,
        Invitation invitation,
        KeycloakUser user,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(request.AuthenticatedUserId))
        {
            await ValidateHostedPasswordCompletionAsync(invitation, user, ct);
            return;
        }

        ValidateAuthenticatedAcceptance(request, invitation, user);
    }

    private async Task ValidateHostedPasswordCompletionAsync(
        Invitation invitation,
        KeycloakUser user,
        CancellationToken ct)
    {
        if (!invitation.PasswordSetupStartedAt.HasValue || string.IsNullOrWhiteSpace(invitation.HostedSetupCompletionTokenHash))
        {
            throw new BadRequestException("This invitation requires Keycloak sign-in to accept. Please sign in and try again.");
        }

        var requiresPasswordSetup = await keycloakService.RequiresPasswordSetupAsync(
            user.Id,
            ct);

        if (requiresPasswordSetup)
        {
            throw new BadRequestException("Complete the password setup before accepting this invitation.");
        }

        logger.LogInformation(
            "Accepting invitation {InvitationId} for new user {UserId} after password setup (unauthenticated)",
            invitation.Id,
            user.Id);
    }

    private void ValidateAuthenticatedAcceptance(
        AcceptInvitationCommand request,
        Invitation invitation,
        KeycloakUser user)
    {
        if (string.IsNullOrWhiteSpace(request.Token))
        {
            throw new BadRequestException("An invitation token is required after Keycloak sign-in.");
        }

        if (request.AuthenticatedUserId != user.Id)
        {
            throw new BadRequestException("The authenticated user does not match the invitation recipient.");
        }

        logger.LogInformation(
            "Accepting invitation {InvitationId} for user {UserId} after Keycloak authentication",
            invitation.Id,
            user.Id);
    }

    private async Task RollbackAsync(
        string userId,
        string groupId,
        bool removeGroupMembership,
        Dictionary<string, string[]> previousAttributes,
        CancellationToken ct)
    {
        try
        {
            await keycloakService.UpdateUserAttributesAsync(userId, previousAttributes, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "Failed to restore Keycloak attributes for user {UserId} during invitation acceptance rollback.",
                userId);
        }

        if (!removeGroupMembership)
        {
            return;
        }

        try
        {
            await keycloakService.RemoveUserFromGroupAsync(userId, groupId, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "Failed to remove Keycloak group membership for user {UserId} during invitation acceptance rollback.",
                userId);
        }
    }
}

