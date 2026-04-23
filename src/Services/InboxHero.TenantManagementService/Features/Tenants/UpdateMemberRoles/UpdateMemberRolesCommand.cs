namespace InboxHero.TenantManagementService.Features.Tenants.UpdateMemberRoles;

public sealed record UpdateMemberRolesCommand(
    Guid TenantId,
    string UserId,
    string[] Roles) : IRequest;

public sealed class UpdateMemberRolesHandler(
    TenantManagementDbContext db,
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

        membership.UpdateRoles(request.Roles);
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Roles updated for user {UserId} in tenant {TenantId}. Roles={Roles}",
            request.UserId, request.TenantId, string.Join(", ", request.Roles));
    }
}
