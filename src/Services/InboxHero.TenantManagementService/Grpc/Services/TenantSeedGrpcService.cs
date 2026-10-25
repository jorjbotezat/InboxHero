using Grpc.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using InboxHero.Shared.Auth;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using InboxHero.TenantManagementService.Infrastructure.Keycloak;

namespace InboxHero.TenantManagementService.Grpc.Services;

/// <summary>
/// Development-only gRPC service for seeding demo tenants in Keycloak and SQL Server.
/// </summary>
[AllowAnonymous]
public sealed class TenantSeedGrpcService(
    TenantManagementDbContext dbContext,
    IKeycloakService keycloakService,
    ILogger<TenantSeedGrpcService> logger,
    IHostEnvironment? environment = null) : TenantSeedGrpc.TenantSeedGrpcBase
{
    private static readonly string[] DefaultTenantRoles =
    [
        InboxHeroRoles.TenantOwner,
        InboxHeroRoles.CampaignManager,
        InboxHeroRoles.TemplateDesigner,
        InboxHeroRoles.ContactManager,
        InboxHeroRoles.Analyst
    ];

    public override async Task<CreateDemoTenantResponse> CreateDemoTenant(
        CreateDemoTenantRequest request,
        ServerCallContext context)
    {
        EnsureDevelopmentEnvironment();

        var tenantName = string.IsNullOrWhiteSpace(request.TenantName)
            ? $"Demo Tenant ({DateTime.UtcNow:yyyy-MM-dd HH:mm})"
            : request.TenantName.Trim();

        var ownerEmail = string.IsNullOrWhiteSpace(request.OwnerEmail)
            ? "owner@inboxhero.local"
            : request.OwnerEmail.Trim().ToLowerInvariant();

        var tenantId = Guid.NewGuid();
        logger.LogInformation("Creating demo tenant {TenantName} ({TenantId}) for {OwnerEmail}...", tenantName, tenantId, ownerEmail);

        try
        {
            // 1. Ensure owner user exists in Keycloak
            var ownerUser = await keycloakService.EnsureUserExistsByEmailAsync(ownerEmail, context.CancellationToken);

            // 2. Ensure Keycloak tenant role groups exist
            await keycloakService.EnsureTenantRoleGroupsAsync(tenantId, DefaultTenantRoles, context.CancellationToken);

            // 3. Assign TenantOwner role in Keycloak
            await keycloakService.SetUserTenantRolesAsync(ownerUser.Id, tenantId, [InboxHeroRoles.TenantOwner], context.CancellationToken);

            // 4. Create SQL Server Tenant aggregate and membership
            var tenant = Tenant.Create(tenantId, tenantName);
            tenant.AddMembership(ownerUser.Id, ownerEmail, [InboxHeroRoles.TenantOwner]);

            dbContext.Tenants.Add(tenant);
            await dbContext.SaveChangesAsync(context.CancellationToken);

            logger.LogInformation("Demo tenant {TenantId} successfully created in Keycloak and SQL Server.", tenantId);

            return new CreateDemoTenantResponse
            {
                Success = true,
                TenantId = tenantId.ToString(),
                TenantName = tenantName,
                OwnerEmail = ownerEmail,
                Message = "Tenant successfully created and assigned to Keycloak owner."
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to create demo tenant {TenantName} for {OwnerEmail}", tenantName, ownerEmail);
            return new CreateDemoTenantResponse
            {
                Success = false,
                TenantId = string.Empty,
                TenantName = tenantName,
                OwnerEmail = ownerEmail,
                Message = $"Error creating demo tenant: {ex.Message}"
            };
        }
    }

    public override async Task<GetTenantsResponse> GetTenants(
        GetTenantsRequest request,
        ServerCallContext context)
    {
        EnsureDevelopmentEnvironment();

        var tenants = await dbContext.Tenants
            .AsNoTracking()
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new TenantSummary
            {
                TenantId = t.Id.ToString(),
                Name = t.Name,
                CreatedAt = t.CreatedAt.ToString("o")
            })
            .ToListAsync(context.CancellationToken);

        var response = new GetTenantsResponse();
        response.Tenants.AddRange(tenants);
        return response;
    }

    private void EnsureDevelopmentEnvironment()
    {
        if (environment is not null && !environment.IsDevelopment())
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, "Seed gRPC endpoints are only available in the Development environment."));
        }
    }
}
