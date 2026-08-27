namespace InboxHero.TenantManagementService.Features.Tenants.UpdateMemberRoles;

public sealed record UpdateMemberRolesCommand(
    Guid TenantId,
    string UserId,
    IReadOnlyCollection<string>? Roles) : IRequest;

public sealed class UpdateMemberRolesHandler(
    TenantManagementDbContext db,
    IKeycloakTenantGroupAdministration tenantGroups,
    ITenantMembershipOperationLock membershipLocks,
    ILogger<UpdateMemberRolesHandler> logger) : IRequestHandler<UpdateMemberRolesCommand>
{
    public async Task Handle(UpdateMemberRolesCommand request, CancellationToken ct)
    {
        var roles = NormalizeRoles(request.Roles);
        await using var membershipLock = await membershipLocks.AcquireAsync(request.TenantId, request.UserId, ct);

        var tenant = await db.Tenants
            .Include(t => t.Memberships)
            .FirstOrDefaultAsync(t => t.Id == request.TenantId, ct)
            ?? throw new NotFoundException($"Tenant {request.TenantId} not found");

        if (!tenant.Memberships.Any(m => m.UserId == request.UserId))
        {
            throw new NotFoundException("Membership not found");
        }

        KeycloakTenantRoleMembershipChange keycloakChange;
        try
        {
            keycloakChange = await tenantGroups.ReplaceUserTenantRoleGroupsAsync(
                request.UserId, request.TenantId, roles, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "Keycloak tenant role update failed for user {UserId}, tenant {TenantId}.",
                request.UserId, request.TenantId);
            throw;
        }

        tenant.UpdateMembershipRoles(request.UserId, roles);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (Exception sqlException)
        {
            logger.LogError(sqlException,
                "SQL membership role update failed after Keycloak synchronization; restoring Keycloak roles. UserId={UserId}, TenantId={TenantId}",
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
                    "Keycloak compensation failed after SQL membership role update failure. UserId={UserId}, TenantId={TenantId}",
                    request.UserId, request.TenantId);
                throw new AggregateException(sqlException, compensationException);
            }

            throw;
        }

        logger.LogInformation(
            "Member roles updated. UserId={UserId}, TenantId={TenantId}, Roles={Roles}",
            request.UserId, request.TenantId, roles);
    }

    private static string[] NormalizeRoles(IReadOnlyCollection<string>? roles)
    {
        if (roles is not { Count: > 0 })
        {
            throw new BadRequestException("At least one tenant role is required");
        }

        try
        {
            return [.. KeycloakTenantGroupPaths.CanonicalizeRoles(roles)];
        }
        catch (ArgumentException exception)
        {
            throw new BadRequestException(exception.Message);
        }
    }
}
