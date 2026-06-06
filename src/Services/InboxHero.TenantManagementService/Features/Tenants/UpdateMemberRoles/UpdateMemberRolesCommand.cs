using System;
using System.Linq;

namespace InboxHero.TenantManagementService.Features.Tenants.UpdateMemberRoles;

public sealed record UpdateMemberRolesCommand(
    Guid TenantId,
    string UserId,
    IReadOnlyCollection<string> Roles) : IRequest;

public sealed class UpdateMemberRolesHandler(
    TenantManagementDbContext db,
    IKeycloakService keycloakService,
    ILogger<UpdateMemberRolesHandler> logger) : IRequestHandler<UpdateMemberRolesCommand>
{
    private static readonly HashSet<string> AllowedRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        InboxHeroRoles.CampaignManager,
        InboxHeroRoles.TemplateDesigner,
        InboxHeroRoles.ContactManager,
        InboxHeroRoles.Analyst,
        InboxHeroRoles.TenantOwner,
    };

    public async Task Handle(UpdateMemberRolesCommand request, CancellationToken ct)
    {
        if (request.Roles is null || request.Roles.Count == 0)
        {
            throw new BadRequestException("Roles must not be null or empty. Provide at least one role.");
        }

        var distinctRoles = request.Roles.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        var tenant = await db.Tenants
            .Include(t => t.Memberships)
            .FirstOrDefaultAsync(t => t.Id == request.TenantId, ct)
            ?? throw new NotFoundException($"Membership for user {request.UserId} in tenant {request.TenantId} not found");

        var membership = tenant.Memberships.FirstOrDefault(m => m.UserId == request.UserId)
            ?? throw new NotFoundException($"Membership for user {request.UserId} in tenant {request.TenantId} not found");

        var invalidRoles = distinctRoles.Where(r => !AllowedRoles.Contains(r)).ToArray();
        if (invalidRoles.Length > 0)
        {
            throw new BadRequestException($"Invalid roles: {string.Join(", ", invalidRoles)}. Allowed roles are: {string.Join(", ", AllowedRoles.OrderBy(role => role, StringComparer.Ordinal))}");
        }

        var user = await keycloakService.GetUserByIdAsync(request.UserId, ct);

        tenant.UpdateMembershipRoles(request.UserId, distinctRoles);

        var membershipsForUser = await db.TenantMemberships
            .Where(existingMembership => existingMembership.UserId == request.UserId && existingMembership.TenantId != request.TenantId)
            .AsNoTracking()
            .ToListAsync(ct);
        membershipsForUser.Add(membership);

        try
        {
            await keycloakService.UpdateMembershipAttributesAsync(request.UserId, membershipsForUser, ct);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await RestoreAttributesAsync(request.UserId, user.Attributes, ct);
            throw;
        }

        logger.LogInformation(
            "Roles updated for user {UserId} in tenant {TenantId}. Roles={Roles}",
            request.UserId, request.TenantId, string.Join(", ", distinctRoles));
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
