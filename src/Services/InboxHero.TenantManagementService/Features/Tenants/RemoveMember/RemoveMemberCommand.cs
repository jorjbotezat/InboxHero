namespace InboxHero.TenantManagementService.Features.Tenants.RemoveMember;

public sealed record RemoveMemberCommand(Guid TenantId, string UserId) : IRequest;

public sealed class RemoveMemberHandler(
    TenantManagementDbContext db,
    IKeycloakService keycloakService,
    ILogger<RemoveMemberHandler> logger) : IRequestHandler<RemoveMemberCommand>
{
    public async Task Handle(RemoveMemberCommand request, CancellationToken ct)
    {
        var tenant = await db.Tenants
            .Include(t => t.Memberships)
            .FirstOrDefaultAsync(t => t.Id == request.TenantId, ct)
            ?? throw new NotFoundException("Membership not found");

        var membership = tenant.Memberships.FirstOrDefault(m => m.UserId == request.UserId)
            ?? throw new NotFoundException("Membership not found");

        var user = await keycloakService.GetUserByIdAsync(request.UserId, ct);

        logger.LogInformation("Resolving Keycloak group for tenant {TenantId}", request.TenantId);
        var groupId = await keycloakService.GetTenantGroupIdAsync(request.TenantId, ct);

        var remainingMemberships = await db.TenantMemberships
            .Where(existingMembership => existingMembership.UserId == request.UserId && existingMembership.TenantId != request.TenantId)
            .AsNoTracking()
            .ToListAsync(ct);

        var removedFromGroup = false;
        tenant.RemoveMembership(request.UserId);

        try
        {
            logger.LogInformation("Removing user {UserId} from tenant group {TenantId} (Keycloak group id: {GroupId})",
                request.UserId, request.TenantId, groupId);
            await keycloakService.RemoveUserFromGroupAsync(request.UserId, groupId, ct);
            removedFromGroup = true;

            await keycloakService.UpdateMembershipAttributesAsync(request.UserId, remainingMemberships, ct);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await RestoreKeycloakStateAsync(request.UserId, groupId, removedFromGroup, user.Attributes, ct);
            throw;
        }

        logger.LogInformation("Member removed. UserId={UserId}, TenantId={TenantId}",
            request.UserId, request.TenantId);
    }

    private async Task RestoreKeycloakStateAsync(
        string userId,
        string groupId,
        bool addUserBackToGroup,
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
                "Failed to restore Keycloak attributes for user {UserId} after member removal rollback.",
                userId);
        }

        if (!addUserBackToGroup)
        {
            return;
        }

        try
        {
            await keycloakService.AddUserToGroupAsync(userId, groupId, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "Failed to re-add Keycloak group membership for user {UserId} after member removal rollback.",
                userId);
        }
    }
}
