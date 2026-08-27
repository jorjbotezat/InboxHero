namespace InboxHero.TenantManagementService.Infrastructure;

/// <summary>Canonical names and paths for tenant role groups.</summary>
public static class KeycloakTenantGroupPaths
{
    public const string TenantsParentName = "tenants";

    private static readonly Dictionary<string, string> CanonicalRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        [InboxHeroRoles.TenantOwner] = InboxHeroRoles.TenantOwner,
        [InboxHeroRoles.CampaignManager] = InboxHeroRoles.CampaignManager,
        [InboxHeroRoles.TemplateDesigner] = InboxHeroRoles.TemplateDesigner,
        [InboxHeroRoles.ContactManager] = InboxHeroRoles.ContactManager,
        [InboxHeroRoles.Analyst] = InboxHeroRoles.Analyst
    };

    public static string TenantPath(Guid tenantId) => $"/{TenantsParentName}/{tenantId:D}";

    public static string RolePath(Guid tenantId, string role) =>
        $"{TenantPath(tenantId)}/{CanonicalizeRole(role)}";

    public static IReadOnlyList<string> CanonicalizeRoles(IEnumerable<string> roles) =>
        roles.Select(CanonicalizeRole).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    public static string CanonicalizeRole(string role)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(role);
        if (!CanonicalRoles.TryGetValue(role, out var canonicalRole))
        {
            throw new ArgumentException($"'{role}' is not an assignable tenant role.", nameof(role));
        }

        return canonicalRole;
    }
}
