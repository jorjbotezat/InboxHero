namespace InboxHero.TenantManagementService.Features.Tenants.UpdateMemberRoles;

public sealed record UpdateMemberRolesCommand(
    Guid TenantId,
    string UserId,
    string[] Roles) : IRequest<UpdateMemberRolesResponse>;

public sealed record UpdateMemberRolesRequest(
    [Required(ErrorMessage = "Roles are required")]
    [MinLength(1, ErrorMessage = "At least one role is required")]
    string[] Roles);

public sealed record UpdateMemberRolesResponse(
    string UserId,
    string[] Roles);

public sealed class UpdateMemberRolesHandler(
    TenantManagementDbContext db,
    IKeycloakService keycloakService,
    ILogger<UpdateMemberRolesHandler> logger) : IRequestHandler<UpdateMemberRolesCommand, UpdateMemberRolesResponse>
{
    private static readonly HashSet<string> AllowedRoles =
    [
        with(StringComparer.OrdinalIgnoreCase),
        InboxHeroRoles.TenantOwner,
        InboxHeroRoles.CampaignManager,
        InboxHeroRoles.TemplateDesigner,
        InboxHeroRoles.ContactManager,
        InboxHeroRoles.Analyst
    ];

    public async Task<UpdateMemberRolesResponse> Handle(UpdateMemberRolesCommand request, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.UserId);

        if (request.Roles == null || request.Roles.Length == 0)
        {
            throw new BadRequestException("At least one role is required.");
        }

        if (Array.FindIndex(request.Roles, role => !AllowedRoles.Contains(role)) is var invalidIndex and >= 0)
        {
            throw new BadRequestException($"Invalid role '{request.Roles[invalidIndex]}'. Allowed roles are: {string.Join(", ", AllowedRoles)}.");
        }

        var tenant = await db.Tenants
            .Include(t => t.Memberships)
            .FirstOrDefaultAsync(t => t.Id == request.TenantId, cancellationToken)
            ?? throw new NotFoundException($"Tenant {request.TenantId} not found.");

        // Domain method validates user membership exists and updates roles
        tenant.UpdateMembershipRoles(request.UserId, request.Roles);

        // Sync with Keycloak group memberships
        await keycloakService.SetUserTenantRolesAsync(request.UserId, request.TenantId, request.Roles, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Updated roles for user {UserId} in tenant {TenantId}. New roles: {Roles}",
            request.UserId, request.TenantId, string.Join(", ", request.Roles));

        return new UpdateMemberRolesResponse(request.UserId, request.Roles);
    }
}
