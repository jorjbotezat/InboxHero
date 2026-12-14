namespace InboxHero.Shared.Auth;

public static class AuthServiceCollectionExtensions
{
    /// <summary>
    /// Adds InboxHero authentication and authorization services with Keycloak integration.
    /// Configures JWT validation, tenant-aware role-based policies, and global PlatformAdmin role.
    /// </summary>
    public static IServiceCollection AddInboxHeroAuth(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        // Add Keycloak JWT authentication (reads from "Keycloak" section in appsettings.json).
        // RequireHttpsMetadata is disabled in development because local Keycloak runs over HTTP.
        services.AddKeycloakWebApiAuthentication(
            configuration,
            options => options.RequireHttpsMetadata = !environment.IsDevelopment());

        // Map Keycloak realm_access.roles → ClaimTypes.Role so IsInRole() and RequireRole() work.
        services.AddTransient<IClaimsTransformation, KeycloakRolesClaimsTransformation>();

        // Add tenant context services (required for TenantRoleHandler DI dependency)
        services.AddTenantContext();

        // Add authorization with role-based policies
        services.AddAuthorizationBuilder()
            // Global role - PlatformAdmin is a realm role in Keycloak.
            // KeycloakRolesClaimsTransformation maps realm_access.roles → ClaimTypes.Role.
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
                policy.AddRequirements(new TenantRoleRequirement(
                    InboxHeroRoles.TemplateDesigner,
                    InboxHeroRoles.TenantOwner)))

            .AddPolicy(InboxHeroPolicies.RequiresTemplateReader, policy =>
                policy.AddRequirements(new TenantRoleRequirement(
                    InboxHeroRoles.TemplateDesigner,
                    InboxHeroRoles.CampaignManager,
                    InboxHeroRoles.TenantOwner)))

            // Analytics - TenantOwner and CampaignManager can view all analytics
            .AddPolicy(InboxHeroPolicies.RequiresAnalystOrTenantOwner, policy =>
                policy.AddRequirements(new TenantRoleRequirement(
                    InboxHeroRoles.Analyst,
                    InboxHeroRoles.CampaignManager,
                    InboxHeroRoles.TenantOwner)))

            .AddPolicy(InboxHeroPolicies.RequiresContactManager, policy =>
                policy.AddRequirements(new TenantRoleRequirement(
                    InboxHeroRoles.ContactManager,
                    InboxHeroRoles.TenantOwner)))

            .AddPolicy(InboxHeroPolicies.RequiresContactSchemaReader, policy =>
                policy.AddRequirements(new TenantRoleRequirement(
                    InboxHeroRoles.ContactManager,
                    InboxHeroRoles.CampaignManager,
                    InboxHeroRoles.Analyst,
                    InboxHeroRoles.TenantOwner)));

        // Register authorization handler for tenant-level role requirements
        services.AddScoped<IAuthorizationHandler, TenantRoleHandler>();

        return services;
    }
}
