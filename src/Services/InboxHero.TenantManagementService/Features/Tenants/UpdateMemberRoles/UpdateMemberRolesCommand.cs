namespace InboxHero.TenantManagementService.Features.Tenants.UpdateMemberRoles;

public sealed record UpdateMemberRolesCommand(
    Guid TenantId,
    string UserId,
    string[] Roles) : IRequest;

public sealed class UpdateMemberRolesHandler(
    TenantManagementDbContext db,
    IKeycloakService keycloakService,
    ILogger<UpdateMemberRolesHandler> logger) : IRequestHandler<UpdateMemberRolesCommand>
{
    private static readonly HashSet<string> AllowedRoles = new(StringComparer.Ordinal)
    {
        InboxHeroRoles.CampaignManager,
        InboxHeroRoles.TemplateDesigner,
        InboxHeroRoles.ContactManager,
        InboxHeroRoles.Analyst,
        InboxHeroRoles.TenantOwner,
    };

    public async Task Handle(UpdateMemberRolesCommand request, CancellationToken ct)
    {
        if (request.Roles is null || request.Roles.Length == 0)
        {
            throw new BadRequestException("Roles must not be null or empty. Provide at least one role.");
        }

        var membership = await db.TenantMemberships
            .FirstOrDefaultAsync(m => m.TenantId == request.TenantId && m.UserId == request.UserId, ct)
            ?? throw new NotFoundException($"Membership for user {request.UserId} in tenant {request.TenantId} not found");

        var invalidRoles = request.Roles.Where(r => !AllowedRoles.Contains(r)).ToArray();
        if (invalidRoles.Length > 0)
        {
            throw new BadRequestException($"Invalid roles: {string.Join(", ", invalidRoles)}. Allowed roles are: {string.Join(", ", AllowedRoles.OrderBy(role => role, StringComparer.Ordinal))}");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var user = await keycloakService.GetUserByIdAsync(request.UserId, ct);

        membership.UpdateRoles(request.Roles);

        var membershipsForUser = await db.TenantMemberships
            .Where(existingMembership => existingMembership.UserId == request.UserId && existingMembership.TenantId != request.TenantId)
            .AsNoTracking()
            .ToListAsync(ct);
        membershipsForUser.Add(membership);

        try
        {
            await keycloakService.UpdateMembershipAttributesAsync(request.UserId, membershipsForUser, ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch
        {
            await RestoreAttributesAsync(request.UserId, user.Attributes, ct);
            throw;
        }

        logger.LogInformation(
            "Roles updated for user {UserId} in tenant {TenantId}. Roles={Roles}",
            request.UserId, request.TenantId, string.Join(", ", request.Roles));
    }

    private async Task RestoreAttributesAsync(
        string userId,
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
                "Failed to restore Keycloak attributes for user {UserId} after role update rollback.",
                userId);
        }
    }
}
