using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace InboxHero.TenantManagementService.Features.Tenants.RemoveMember;

public sealed record RemoveMemberCommand(Guid TenantId, string UserId) : IRequest;

public sealed class RemoveMemberHandler(
    TenantManagementDbContext db,
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<RemoveMemberHandler> logger) : IRequestHandler<RemoveMemberCommand>
{
    public async Task Handle(RemoveMemberCommand request, CancellationToken ct)
    {
        var membership = await db.TenantMemberships
            .FirstOrDefaultAsync(m => m.TenantId == request.TenantId && m.UserId == request.UserId, ct)
            ?? throw new InvalidOperationException("Membership not found");

        var adminClient = httpClientFactory.CreateClient("keycloak-admin");
        var realm = configuration["Keycloak:realm"] ?? "inboxhero";

        // TODO: Add admin service account token to Authorization header

        // Remove user from Keycloak group
        logger.LogInformation("Removing user {UserId} from tenant group {TenantId}",
            request.UserId, request.TenantId);
        await adminClient.DeleteAsync(
            $"/admin/realms/{realm}/users/{request.UserId}/groups/{request.TenantId}", ct);

        // Remove membership record
        db.TenantMemberships.Remove(membership);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Member removed. UserId={UserId}, TenantId={TenantId}",
            request.UserId, request.TenantId);
    }
}
