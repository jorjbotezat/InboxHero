namespace InboxHero.TenantManagementService.Features.Tenants.RemoveMember;

public sealed record RemoveMemberCommand(Guid TenantId, string UserId) : IRequest;

public sealed class RemoveMemberHandler(
    TenantManagementDbContext db,
    IKeycloakTenantGroupAdministration tenantGroups,
    ITenantMembershipOperationLock membershipLocks,
    ILogger<RemoveMemberHandler> logger) : IRequestHandler<RemoveMemberCommand>
{
    public async Task Handle(RemoveMemberCommand request, CancellationToken ct)
    {
        await using var membershipLock = await membershipLocks.AcquireAsync(request.TenantId, request.UserId, ct);
        var membership = await db.TenantMemberships
            .FirstOrDefaultAsync(m => m.TenantId == request.TenantId && m.UserId == request.UserId, ct)
            ?? throw new NotFoundException("Membership not found");

        KeycloakTenantRoleMembershipChange keycloakChange;
        try
        {
            keycloakChange = await tenantGroups.RemoveUserTenantRoleGroupsAsync(
                request.UserId, request.TenantId, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Keycloak group removal failed for user {UserId}, tenant {TenantId}.",
                request.UserId, request.TenantId);
            throw;
        }

        db.TenantMemberships.Remove(membership);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (Exception sqlException)
        {
            logger.LogError(sqlException,
                "SQL membership deletion failed after Keycloak group removal; restoring Keycloak roles. UserId={UserId}, TenantId={TenantId}",
                request.UserId, request.TenantId);
            try
            {
                using var compensationTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await tenantGroups.ReplaceUserTenantRoleGroupsAsync(
                    request.UserId, request.TenantId, keycloakChange.PreviousRoles, compensationTimeout.Token);
            }
            catch (Exception compensationException)
            {
                logger.LogCritical(compensationException,
                    "Keycloak compensation failed after SQL membership deletion failure. UserId={UserId}, TenantId={TenantId}",
                    request.UserId, request.TenantId);
                throw new AggregateException(sqlException, compensationException);
            }

            throw;
        }

        logger.LogInformation("Member removed. UserId={UserId}, TenantId={TenantId}",
            request.UserId, request.TenantId);
    }
}
