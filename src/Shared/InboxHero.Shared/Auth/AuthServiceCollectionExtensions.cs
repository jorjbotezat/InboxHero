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
            .AddPolicy(InboxHeroPolicies.RequiresPlatformAdmin, policy =>
                policy.RequireRole(InboxHeroRoles.PlatformAdmin))
            
            // Tenant-level roles - validated via TenantRoleHandler against ITenantContext.Roles
            .AddPolicy(InboxHeroPolicies.RequiresTenantOwner, policy =>
                policy.AddRequirements(new TenantRoleRequirement(InboxHeroRoles.TenantOwner)))
            
            // Campaign management - TenantOwner can manage campaigns
            .AddPolicy(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner, policy =>
                policy.AddRequirements(new TenantRoleRequirement(
                    InboxHeroRoles.CampaignManager, 
                    InboxHeroRoles.TenantOwner)))
            
            .AddPolicy(InboxHeroPolicies.RequiresTemplateDesigner, policy =>
                policy.AddRequirements(new TenantRoleRequirement(InboxHeroRoles.TemplateDesigner)))
            
            // Analytics - TenantOwner can view all analytics
            .AddPolicy(InboxHeroPolicies.RequiresAnalystOrTenantOwner, policy =>
                policy.AddRequirements(new TenantRoleRequirement(
                    InboxHeroRoles.Analyst, 
                    InboxHeroRoles.TenantOwner)))
            
            .AddPolicy(InboxHeroPolicies.RequiresContactManager, policy =>
                policy.AddRequirements(new TenantRoleRequirement(InboxHeroRoles.ContactManager)));

        // Register authorization handler for tenant-level role requirements
        services.AddScoped<IAuthorizationHandler, TenantRoleHandler>();

        return services;
    }
}
