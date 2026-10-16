namespace InboxHero.TenantManagementService.Features.Tenants.RemoveMember;

public sealed record RemoveMemberCommand(Guid TenantId, string UserId) : IRequest;

public sealed class RemoveMemberHandler(
    TenantManagementDbContext db,
    IKeycloakService keycloakService,
    ILogger<RemoveMemberHandler> logger) : IRequestHandler<RemoveMemberCommand>
{
    public async Task Handle(RemoveMemberCommand request, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.UserId);

        var tenant = await db.Tenants
            .Include(t => t.Memberships)
            .FirstOrDefaultAsync(t => t.Id == request.TenantId, ct)
            ?? throw new NotFoundException($"Tenant {request.TenantId} not found.");

        // Domain method removes membership from aggregate boundary
        tenant.RemoveMembership(request.UserId);

        // Remove user from all Keycloak tenant groups
        await keycloakService.RemoveUserFromTenantAsync(request.UserId, request.TenantId, ct);

        await db.SaveChangesAsync(ct);

        logger.LogInformation("Member {UserId} removed from tenant {TenantId}", request.UserId, request.TenantId);
    }
}
