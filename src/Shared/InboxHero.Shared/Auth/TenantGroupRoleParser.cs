namespace InboxHero.Shared.Auth;

/// <summary>
/// Parses tenant roles emitted by Keycloak's group membership mapper.
/// Valid role groups use the exact path <c>/tenants/{tenantId}/{role}</c>.
/// </summary>
public static class TenantGroupRoleParser
{
    private static readonly Dictionary<string, string> AssignableTenantRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        [InboxHeroRoles.TenantOwner] = InboxHeroRoles.TenantOwner,
        [InboxHeroRoles.CampaignManager] = InboxHeroRoles.CampaignManager,
        [InboxHeroRoles.TemplateDesigner] = InboxHeroRoles.TemplateDesigner,
        [InboxHeroRoles.ContactManager] = InboxHeroRoles.ContactManager,
        [InboxHeroRoles.Analyst] = InboxHeroRoles.Analyst
    };

    public static IReadOnlyList<Guid> ExtractTenantIds(IEnumerable<string?> groupPaths)
    {
        if (groupPaths is null)
        {
            return [];
        }

        var tenantIds = new HashSet<Guid>();

        foreach (var groupPath in groupPaths)
        {
            if (TryParseTenantRolePath(groupPath, out var tenantId, out _))
            {
                tenantIds.Add(tenantId);
            }
        }

        return tenantIds.ToArray();
    }

    public static IReadOnlyList<string> ExtractRolesForTenant(
        IEnumerable<string?> groupPaths,
        Guid tenantId)
    {
        if (groupPaths is null || tenantId == Guid.Empty)
        {
            return [];
        }

        var roles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var groupPath in groupPaths)
        {
            if (TryParseTenantRolePath(groupPath, out var pathTenantId, out var role) &&
                pathTenantId == tenantId)
            {
                roles.Add(role);
            }
        }

        return roles.ToArray();
    }

    public static bool TryNormalizeTenantRole(string? role, out string canonicalRole)
    {
        canonicalRole = string.Empty;
        if (string.IsNullOrWhiteSpace(role) ||
            !AssignableTenantRoles.TryGetValue(role, out var normalizedRole))
        {
            return false;
        }

        canonicalRole = normalizedRole;
        return true;
    }

    private static bool TryParseTenantRolePath(
        string? groupPath,
        out Guid tenantId,
        out string role)
    {
        tenantId = Guid.Empty;
        role = string.Empty;

        if (string.IsNullOrEmpty(groupPath))
        {
            return false;
        }

        var segments = groupPath.Split('/');
        if (segments.Length != 4 ||
            segments[0].Length != 0 ||
            !segments[1].Equals("tenants", StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParse(segments[2], out tenantId) ||
            tenantId == Guid.Empty ||
            !TryNormalizeTenantRole(segments[3], out var canonicalRole))
        {
            return false;
        }

        role = canonicalRole!;
        return true;
    }
}
