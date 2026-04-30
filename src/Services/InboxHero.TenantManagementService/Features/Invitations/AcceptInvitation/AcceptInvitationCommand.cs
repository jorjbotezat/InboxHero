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
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var invitation = await GetInvitationAsync(request, ct);
        var user = await GetInvitedUserAsync(invitation, ct);

        await ValidateAcceptanceAsync(request, invitation, user, ct);

        var tenant = await GetTenantAsync(invitation, ct);
        var existingMembership = tenant.Memberships.FirstOrDefault(m => m.UserId == user.Id);
        var membershipContext = await ResolveMembershipContextAsync(
            invitation,
            user,
            tenant,
            existingMembership,
            ct);

        try
        {
            await ApplyAcceptanceAsync(invitation, user, membershipContext, ct);
            await transaction.CommitAsync(ct);
        }
        catch
        {
            await RollbackAsync(
                user.Id,
                membershipContext.GroupId,
                !membershipContext.WasAlreadyInGroup,
                membershipContext.PreviousAttributes,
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

            invitation = await invitationLookup.GetInvitationByCompletionTokenForUpdateAsync(
                request.CompletionToken ?? string.Empty,
                ct);
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(request.CompletionToken))
            {
                throw new BadRequestException("Authenticated invitation acceptance requires the original invitation token only.");
            }

            invitation = await invitationLookup.GetInvitationByTokenForUpdateAsync(
                request.Token ?? string.Empty,
                ct);
        }

        invitation.EnsureCanBeAccepted();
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

    private async Task<Tenant> GetTenantAsync(
        Invitation invitation,
        CancellationToken ct)
    {
        return await db.Tenants
            .Include(t => t.Memberships)
            .FirstOrDefaultAsync(t => t.Id == invitation.TenantId, ct)
            ?? throw new NotFoundException($"Tenant {invitation.TenantId} not found");
    }

    private async Task<AcceptanceMembershipContext> ResolveMembershipContextAsync(
        Invitation invitation,
        KeycloakUser user,
        Tenant tenant,
        TenantMembership? existingMembership,
        CancellationToken ct)
    {
        logger.LogInformation("Resolving Keycloak group for tenant {TenantId}", invitation.TenantId);
        var groupId = await keycloakService.GetTenantGroupIdAsync(invitation.TenantId, ct);
        var wasAlreadyInGroup = await keycloakService.IsUserInGroupAsync(user.Id, groupId, ct);

        return new AcceptanceMembershipContext(
            tenant,
            existingMembership,
            groupId,
            wasAlreadyInGroup,
            user.Attributes);
    }

    private async Task ApplyAcceptanceAsync(
        Invitation invitation,
        KeycloakUser user,
        AcceptanceMembershipContext context,
        CancellationToken ct)
    {
        logger.LogInformation("Adding user {UserId} to tenant group {TenantId} (Keycloak group id: {GroupId})",
            user.Id, invitation.TenantId, context.GroupId);
        await keycloakService.AddUserToGroupAsync(user.Id, context.GroupId, ct);

        var membershipsForUser = await UpsertMembershipAsync(context, invitation, user, ct);
        await keycloakService.UpdateMembershipAttributesAsync(user.Id, membershipsForUser, ct);

        invitation.Accept();
        await db.SaveChangesAsync(ct);
    }

    private async Task<IReadOnlyCollection<TenantMembership>> UpsertMembershipAsync(
        AcceptanceMembershipContext context,
        Invitation invitation,
        KeycloakUser user,
        CancellationToken ct)
    {
        var membershipsForUser = await db.TenantMemberships
            .Where(membership => membership.UserId == user.Id && membership.TenantId != invitation.TenantId)
            .ToListAsync(ct);

        if (context.ExistingMembership is null)
        {
            logger.LogInformation("Creating new membership for user {UserId} in tenant {TenantId}",
                user.Id, invitation.TenantId);
            var newMembership = context.Tenant.AddMembership(user.Id, invitation.InviteeEmail, invitation.Roles);
            db.TenantMemberships.Add(newMembership); // Explicitly track the new membership
            membershipsForUser.Add(newMembership);
            return membershipsForUser;
        }

        logger.LogInformation("Updating existing membership for user {UserId} in tenant {TenantId}",
            user.Id, invitation.TenantId);
        context.ExistingMembership.UpdateRoles(invitation.Roles);
        membershipsForUser.Add(context.ExistingMembership);
        return membershipsForUser;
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

    private sealed record AcceptanceMembershipContext(
        Tenant Tenant,
        TenantMembership? ExistingMembership,
        string GroupId,
        bool WasAlreadyInGroup,
        Dictionary<string, string[]> PreviousAttributes);
}
