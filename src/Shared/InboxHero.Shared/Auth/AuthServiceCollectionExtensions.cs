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

        // Add tenant context services (required for PermissionHandler DI dependency)
        services.AddTenantContext();

        // Register permission provider (Static implementation for now, can be swapped for Keycloak-driven)
        services.AddSingleton<IPermissionProvider, StaticPermissionProvider>();

        // Add authorization with permission-based policies
        services.AddAuthorizationBuilder()
            // Global role - PlatformAdmin is a realm role in Keycloak.
            .AddPolicy(InboxHeroPolicies.RequiresPlatformAdmin, policy =>
                policy.RequireRole(InboxHeroRoles.PlatformAdmin))
            
            // Tenant Management
            .AddPolicy(InboxHeroPolicies.RequiresTenantOwner, policy =>
                policy.AddRequirements(new PermissionRequirement(InboxHeroPermissions.TenantManage)))
            
            // Campaign management
            .AddPolicy(InboxHeroPolicies.RequiresCampaignManager, policy =>
                policy.AddRequirements(new PermissionRequirement(InboxHeroPermissions.CampaignsManage)))
            
            .AddPolicy(InboxHeroPolicies.RequiresCampaignView, policy =>
                policy.AddRequirements(new PermissionRequirement(InboxHeroPermissions.CampaignsView)))
            
            // Template management
            .AddPolicy(InboxHeroPolicies.RequiresTemplateManager, policy =>
                policy.AddRequirements(new PermissionRequirement(InboxHeroPermissions.TemplatesManage)))
            
            .AddPolicy(InboxHeroPolicies.RequiresTemplateView, policy =>
                policy.AddRequirements(new PermissionRequirement(InboxHeroPermissions.TemplatesView)))
            
            // Analytics
            .AddPolicy(InboxHeroPolicies.RequiresAnalyst, policy =>
                policy.AddRequirements(new PermissionRequirement(InboxHeroPermissions.AnalyticsView)))
            
            // Contact management
            .AddPolicy(InboxHeroPolicies.RequiresContactManager, policy =>
                policy.AddRequirements(new PermissionRequirement(InboxHeroPermissions.ContactsManage)))
            
            .AddPolicy(InboxHeroPolicies.RequiresContactView, policy =>
                policy.AddRequirements(new PermissionRequirement(InboxHeroPermissions.ContactsView)))
            
            // Segment management
            .AddPolicy(InboxHeroPolicies.RequiresSegmentManager, policy =>
                policy.AddRequirements(new PermissionRequirement(InboxHeroPermissions.SegmentsManage)))
            
            .AddPolicy(InboxHeroPolicies.RequiresSegmentView, policy =>
                policy.AddRequirements(new PermissionRequirement(InboxHeroPermissions.SegmentsView)));

        // Register authorization handler for permission requirements
        services.AddScoped<IAuthorizationHandler, PermissionHandler>();

        return services;
    }
}
