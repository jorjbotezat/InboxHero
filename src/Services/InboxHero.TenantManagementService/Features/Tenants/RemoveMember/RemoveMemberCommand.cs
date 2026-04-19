namespace InboxHero.TenantManagementService.Features.Tenants.RemoveMember;

public sealed record RemoveMemberCommand(Guid TenantId, string UserId) : IRequest;

public sealed class RemoveMemberHandler(
    TenantManagementDbContext db,
    IHttpClientFactory httpClientFactory,
    IOptions<KeycloakAdminOptions> keycloakOptions,
    ILogger<RemoveMemberHandler> logger) : IRequestHandler<RemoveMemberCommand>
{
    public async Task Handle(RemoveMemberCommand request, CancellationToken ct)
    {
        var membership = await db.TenantMemberships
            .FirstOrDefaultAsync(m => m.TenantId == request.TenantId && m.UserId == request.UserId, ct)
            ?? throw new NotFoundException("Membership not found");

        var adminClient = httpClientFactory.CreateClient("keycloak-admin");
        var realm = keycloakOptions.Value.Realm;

        // Resolve Keycloak group id by tenant name
        logger.LogInformation("Resolving Keycloak group for tenant {TenantId}", request.TenantId);
        var groupsResponse = await adminClient.GetAsync(
            $"/admin/realms/{realm}/groups?search={request.TenantId}&exact=true", ct);
        groupsResponse.EnsureSuccessStatusCode();
        var groups = await groupsResponse.Content.ReadFromJsonAsync<JsonElement[]>(ct) ?? [];
        
        if (groups.Length == 0)
        {
            throw new NotFoundException($"Tenant group {request.TenantId} not found in Keycloak");
        }

        var group = groups[0];
        var groupId = group.GetProperty("id").GetString()!;

        // Remove user from Keycloak group (using resolved Keycloak internal group id)
        logger.LogInformation("Removing user {UserId} from tenant group {TenantId} (Keycloak group id: {GroupId})",
            request.UserId, request.TenantId, groupId);
        var removeResponse = await adminClient.DeleteAsync(
            $"/admin/realms/{realm}/users/{request.UserId}/groups/{groupId}", ct);
        removeResponse.EnsureSuccessStatusCode();

        // Remove membership record
        db.TenantMemberships.Remove(membership);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Member removed. UserId={UserId}, TenantId={TenantId}",
            request.UserId, request.TenantId);
    }
}
