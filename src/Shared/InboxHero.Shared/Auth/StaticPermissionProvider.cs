namespace InboxHero.Shared.Auth;

/// <summary>
/// A permission provider that uses a hardcoded mapping between roles and permissions.
/// This acts as a placeholder until permissions are fully managed via Keycloak or a database.
/// Also supports direct permission roles prefixed with 'permission:'.
/// </summary>
public sealed class StaticPermissionProvider : IPermissionProvider
{
    private static readonly Dictionary<string, HashSet<string>> RolePermissions = new(StringComparer.OrdinalIgnoreCase)
    {
        [InboxHeroRoles.PlatformAdmin] = new() { InboxHeroPermissions.PlatformAdmin },
        [InboxHeroRoles.TenantOwner] = new() 
        { 
            InboxHeroPermissions.ContactsView, InboxHeroPermissions.ContactsManage,
            InboxHeroPermissions.CampaignsView, InboxHeroPermissions.CampaignsManage,
            InboxHeroPermissions.TemplatesView, InboxHeroPermissions.TemplatesManage,
            InboxHeroPermissions.SegmentsView, InboxHeroPermissions.SegmentsManage,
            InboxHeroPermissions.AnalyticsView, InboxHeroPermissions.TenantManage
        },
        [InboxHeroRoles.CampaignManager] = new()
        {
            InboxHeroPermissions.CampaignsManage, InboxHeroPermissions.CampaignsView,
            InboxHeroPermissions.ContactsView, InboxHeroPermissions.SegmentsView,
            InboxHeroPermissions.TemplatesView, InboxHeroPermissions.AnalyticsView
        },
        [InboxHeroRoles.TemplateDesigner] = new()
        {
            InboxHeroPermissions.TemplatesManage, InboxHeroPermissions.TemplatesView
        },
        [InboxHeroRoles.ContactManager] = new()
        {
            InboxHeroPermissions.ContactsManage, InboxHeroPermissions.ContactsView,
            InboxHeroPermissions.SegmentsManage, InboxHeroPermissions.SegmentsView
        },
        [InboxHeroRoles.Analyst] = new()
        {
            InboxHeroPermissions.AnalyticsView, InboxHeroPermissions.CampaignsView
        }
    };

    public bool HasPermission(IEnumerable<string> roles, string permission)
    {
        var roleList = roles as IReadOnlyList<string> ?? roles.ToList();
        
        // PlatformAdmin bypasses all tenant-level permission requirements
        if (roleList.Contains(InboxHeroRoles.PlatformAdmin, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (var role in roleList)
        {
            // 1. Direct permission roles from Token (Keycloak-native)
            if (role.StartsWith("permission:", StringComparison.OrdinalIgnoreCase))
            {
                var normalized = NormalizePermissionName(role);
                if (normalized != null && normalized.Equals(permission, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            // 2. Map functional roles (Legacy/Static fallback)
            if (RolePermissions.TryGetValue(role, out var permissions) && permissions.Contains(permission))
            {
                return true;
            }
        }
        
        return false;
    }

    public IEnumerable<string> GetPermissions(IEnumerable<string> roles)
    {
        var roleList = roles as IReadOnlyList<string> ?? roles.ToList();
        var permissions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (roleList.Contains(InboxHeroRoles.PlatformAdmin, StringComparer.OrdinalIgnoreCase))
        {
            return new[] { InboxHeroPermissions.PlatformAdmin };
        }

        foreach (var role in roleList)
        {
            // 1. Direct permission roles from Token
            if (role.StartsWith("permission:", StringComparison.OrdinalIgnoreCase))
            {
                var normalized = NormalizePermissionName(role);
                if (normalized != null) permissions.Add(normalized);
                continue;
            }

            // 2. Map functional roles
            if (RolePermissions.TryGetValue(role, out var rolePerms))
            {
                foreach (var p in rolePerms) permissions.Add(p);
            }
        }

        return permissions;
    }

    private static string? NormalizePermissionName(string keycloakRole)
    {
        var parts = keycloakRole.Split(':');
        if (parts.Length < 3) return null;

        var module = char.ToUpper(parts[1][0]) + parts[1][1..];
        var action = char.ToUpper(parts[2][0]) + parts[2][1..];
        
        return $"{module}.{action}";
    }
}
