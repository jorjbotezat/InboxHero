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
