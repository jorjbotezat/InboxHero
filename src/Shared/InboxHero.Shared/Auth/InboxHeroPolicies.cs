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
    /// Requires permission to manage campaigns.
    /// </summary>
    public const string RequiresCampaignManager = "RequiresCampaignManager";

    /// <summary>
    /// Requires permission to view campaigns.
    /// </summary>
    public const string RequiresCampaignView = "RequiresCampaignView";

    /// <summary>
    /// Requires permission to manage templates.
    /// </summary>
    public const string RequiresTemplateManager = "RequiresTemplateManager";

    /// <summary>
    /// Requires permission to view templates.
    /// </summary>
    public const string RequiresTemplateView = "RequiresTemplateView";

    /// <summary>
    /// Requires permission to view analytics.
    /// </summary>
    public const string RequiresAnalyst = "RequiresAnalyst";

    /// <summary>
    /// Requires permission to manage contacts.
    /// </summary>
    public const string RequiresContactManager = "RequiresContactManager";

    /// <summary>
    /// Requires permission to view contacts.
    /// </summary>
    public const string RequiresContactView = "RequiresContactView";

    /// <summary>
    /// Requires permission to manage segments.
    /// </summary>
    public const string RequiresSegmentManager = "RequiresSegmentManager";

    /// <summary>
    /// Requires permission to view segments.
    /// </summary>
    public const string RequiresSegmentView = "RequiresSegmentView";

    // Legacy/Combined Policies for backward compatibility during migration
    public const string RequiresCampaignManagerOrTenantOwner = RequiresCampaignManager;
    public const string RequiresTemplateDesigner = RequiresTemplateManager;
    public const string RequiresAnalystOrTenantOwner = RequiresAnalyst;
}
