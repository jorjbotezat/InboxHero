using Keycloak.AuthServices.Authentication;
using Keycloak.AuthServices.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace InboxHero.Shared.Auth;

public static class AuthServiceCollectionExtensions
{
    /// <summary>
    /// Adds InboxHero authentication and authorization services with Keycloak integration.
    /// Configures JWT validation, tenant-aware role-based policies, and global PlatformAdmin role.
    /// </summary>
    public static IServiceCollection AddInboxHeroAuth(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Add Keycloak JWT authentication (reads from "Keycloak" section in appsettings.json)
        services.AddKeycloakWebApiAuthentication(configuration);

        // Add authorization with role-based policies
        services.AddAuthorizationBuilder()
            // Global role - PlatformAdmin is a realm role in Keycloak
            // The Keycloak middleware automatically maps realm roles to ClaimTypes.Role
            .AddPolicy("RequiresPlatformAdmin", policy =>
                policy.RequireRole("PlatformAdmin"))
            
            // Tenant-level roles - validated via TenantRoleHandler against ITenantContext.Roles
            .AddPolicy("RequiresTenantOwner", policy =>
                policy.AddRequirements(new TenantRoleRequirement("TenantOwner")))
            .AddPolicy("RequiresCampaignManager", policy =>
                policy.AddRequirements(new TenantRoleRequirement("CampaignManager")))
            .AddPolicy("RequiresTemplateDesigner", policy =>
                policy.AddRequirements(new TenantRoleRequirement("TemplateDesigner")))
            .AddPolicy("RequiresApprover", policy =>
                policy.AddRequirements(new TenantRoleRequirement("Approver")))
            .AddPolicy("RequiresDeveloper", policy =>
                policy.AddRequirements(new TenantRoleRequirement("Developer")))
            .AddPolicy("RequiresAnalyst", policy =>
                policy.AddRequirements(new TenantRoleRequirement("Analyst")))
            .AddPolicy("RequiresContactManager", policy =>
                policy.AddRequirements(new TenantRoleRequirement("ContactManager")));

        // Register authorization handler for tenant-level role requirements
        services.AddScoped<IAuthorizationHandler, TenantRoleHandler>();

        return services;
    }
}
