namespace InboxHero.TenantManagementService.Features.Invitations.AcceptInvitation;

public sealed record AcceptInvitationCommand(
    string? Token,
    string? CompletionToken,
    string? AuthenticatedUserId = null) : IRequest<AcceptInvitationResponse>;

public sealed record AcceptInvitationResponse(
    Guid TenantId,
    string[] Roles);

public sealed class AcceptInvitationHandler(
    TenantManagementDbContext db,
    IInvitationLookup invitationLookup,
    IKeycloakService keycloakService,
    ILogger<AcceptInvitationHandler> logger) : IRequestHandler<AcceptInvitationCommand, AcceptInvitationResponse>
{
    public async Task<AcceptInvitationResponse> Handle(AcceptInvitationCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Token) && string.IsNullOrWhiteSpace(request.CompletionToken))
        {
            throw new BadRequestException("Either Token or CompletionToken must be provided.");
        }

        Invitation invitation;

        if (!string.IsNullOrWhiteSpace(request.CompletionToken))
        {
            var completionTokenHash = InvitationTokenHasher.HashToken(request.CompletionToken);
            invitation = await invitationLookup.GetByCompletionTokenHashAsync(completionTokenHash, cancellationToken)
                ?? throw new NotFoundException("Invitation not found.");

            invitation.EnsureCanBeAccepted();

            var keycloakUser = await keycloakService.GetUserByEmailAsync(invitation.InviteeEmail, cancellationToken)
                ?? throw new NotFoundException($"Keycloak user for {invitation.InviteeEmail} not found.");

            if (!string.IsNullOrWhiteSpace(request.AuthenticatedUserId) &&
                !string.Equals(request.AuthenticatedUserId, keycloakUser.Id, StringComparison.OrdinalIgnoreCase))
            {
                throw new BadRequestException("Authenticated user does not match the invitation email.");
            }

            var requiresPassword = await keycloakService.RequiresPasswordSetupAsync(keycloakUser.Id, cancellationToken);
            if (requiresPassword)
            {
                throw new BadRequestException("Password setup must be completed before accepting invitation.");
            }

            return await CompleteAcceptanceAsync(invitation, keycloakUser.Id, cancellationToken);
        }
        else
        {
            var tokenHash = InvitationTokenHasher.HashToken(request.Token!);
            invitation = await invitationLookup.GetByTokenHashAsync(tokenHash, cancellationToken)
                ?? throw new NotFoundException("Invitation not found.");

            invitation.EnsureCanBeAccepted();

            var keycloakUser = await keycloakService.GetUserByEmailAsync(invitation.InviteeEmail, cancellationToken)
                ?? throw new NotFoundException($"Keycloak user for {invitation.InviteeEmail} not found.");

            if (!string.IsNullOrWhiteSpace(request.AuthenticatedUserId))
            {
                if (!string.Equals(request.AuthenticatedUserId, keycloakUser.Id, StringComparison.OrdinalIgnoreCase))
                {
                    throw new BadRequestException("Authenticated user does not match the invitation email.");
                }
            }
            else
            {
                var requiresPassword = await keycloakService.RequiresPasswordSetupAsync(keycloakUser.Id, cancellationToken);
                if (requiresPassword)
                {
                    throw new BadRequestException("Password setup is required before accepting invitation.");
                }
            }

            return await CompleteAcceptanceAsync(invitation, keycloakUser.Id, cancellationToken);
        }
    }

    private async Task<AcceptInvitationResponse> CompleteAcceptanceAsync(
        Invitation invitation,
        string userId,
        CancellationToken ct)
    {
        var tenant = await db.Tenants
            .Include(t => t.Memberships)
            .FirstOrDefaultAsync(t => t.Id == invitation.TenantId, ct)
            ?? throw new NotFoundException($"Tenant {invitation.TenantId} not found.");

        var existingMembership = tenant.Memberships.FirstOrDefault(m => m.UserId == userId);
        if (existingMembership is null)
        {
            logger.LogInformation("Adding membership for user {UserId} to tenant {TenantId}", userId, invitation.TenantId);
            tenant.AddMembership(userId, invitation.InviteeEmail, invitation.Roles);
        }
        else
        {
            logger.LogInformation("Updating membership roles for user {UserId} in tenant {TenantId}", userId, invitation.TenantId);
            tenant.UpdateMembershipRoles(userId, invitation.Roles);
        }

        // Synchronize Keycloak /tenants/{tenantId}/{role} group memberships
        await keycloakService.SetUserTenantRolesAsync(userId, invitation.TenantId, invitation.Roles, ct);

        // Mark invitation accepted and record timestamps
        invitation.Accept();

        await db.SaveChangesAsync(ct);

        logger.LogInformation("Invitation accepted successfully. InvitationId={InvitationId}, TenantId={TenantId}, UserId={UserId}",
            invitation.Id, invitation.TenantId, userId);

        return new AcceptInvitationResponse(
            TenantId: invitation.TenantId,
            Roles: invitation.Roles);
    }
}
