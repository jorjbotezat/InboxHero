namespace InboxHero.Shared.Auth;

/// <summary>
/// Defines the role names used in InboxHero for both realm-level (Keycloak global) and tenant-level roles.
/// </summary>
public static class InboxHeroRoles
{
    /// <summary>
    /// Global platform administrator with access to all tenants and administrative functions.
    /// This is a Keycloak realm role.
    /// </summary>
    public const string PlatformAdmin = "PlatformAdmin";

    /// <summary>
    /// Owner of a tenant with full administrative access to all tenant resources.
    /// Can perform all tenant-level operations.
    /// </summary>
    public const string TenantOwner = "TenantOwner";

    /// <summary>
    /// Can create, schedule, pause, resume, and cancel campaigns.
    /// </summary>
    public const string CampaignManager = "CampaignManager";

    /// <summary>
    /// Can create, edit, publish, and unpublish email templates.
    /// </summary>
    public const string TemplateDesigner = "TemplateDesigner";

    /// <summary>
    /// Can create, update, and delete contacts and manage contact lists.
    /// </summary>
    public const string ContactManager = "ContactManager";

    /// <summary>
    /// Can view campaign analytics, open/click tracking summaries, and performance reports.
    /// </summary>
    public const string Analyst = "Analyst";
}

/// <summary>
/// Defines the authorization policy names used for endpoint-level authorization.
/// Policies are registered in <see cref="AuthServiceCollectionExtensions.AddInboxHeroAuth"/>.
/// </summary>
public static class InboxHeroPolicies
{
    /// <summary>
    /// Requires the user to have the global PlatformAdmin realm role.
    /// </summary>
    public const string RequiresPlatformAdmin = "RequiresPlatformAdmin";

    /// <summary>
    /// Requires the user to have the TenantOwner role for the current tenant.
    /// </summary>
    public const string RequiresTenantOwner = "RequiresTenantOwner";

    /// <summary>
    /// Requires the user to have either CampaignManager OR TenantOwner role for the current tenant.
    /// TenantOwner can perform all campaign management operations.
    /// </summary>
    public const string RequiresCampaignManagerOrTenantOwner = "RequiresCampaignManagerOrTenantOwner";

    /// <summary>
    /// Requires the user to have either TemplateDesigner OR TenantOwner role for the current tenant.
    /// Allows creating, editing, and publishing email templates.
    /// </summary>
    public const string RequiresTemplateDesigner = "RequiresTemplateDesigner";

    /// <summary>
    /// Requires the user to have either TemplateDesigner, CampaignManager, OR TenantOwner role for the current tenant.
    /// Allows viewing and selecting email templates when designing templates or creating campaigns.
    /// </summary>
    public const string RequiresTemplateReader = "RequiresTemplateReader";

    /// <summary>
    /// Requires the user to have either Analyst OR TenantOwner role for the current tenant.
    /// TenantOwner can view all analytics for their tenant.
    /// </summary>
    public const string RequiresAnalystOrTenantOwner = "RequiresAnalystOrTenantOwner";

    /// <summary>
    /// Requires the user to have either ContactManager OR TenantOwner role for the current tenant.
    /// TenantOwner can manage all contacts in their workspace.
    /// </summary>
    public const string RequiresContactManager = "RequiresContactManager";
}
