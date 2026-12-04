namespace InboxHero.Shared.Auth;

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

    /// <summary>
    /// Requires the user to have either ContactManager, CampaignManager, Analyst, OR TenantOwner role for the current tenant.
    /// Allows reading contact custom-field schemas across contacts, campaigns, and analytics workflows.
    /// </summary>
    public const string RequiresContactSchemaReader = "RequiresContactSchemaReader";
}
