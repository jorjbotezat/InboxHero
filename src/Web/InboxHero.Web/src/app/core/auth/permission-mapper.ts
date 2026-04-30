import { Permissions } from './permissions';

const RolePermissions: Record<string, string[]> = {
  'PlatformAdmin': [Permissions.Platform.Admin],
  'TenantOwner': [
    Permissions.Contacts.View, Permissions.Contacts.Manage,
    Permissions.Campaigns.View, Permissions.Campaigns.Manage,
    Permissions.Templates.View, Permissions.Templates.Manage,
    Permissions.Segments.View, Permissions.Segments.Manage,
    Permissions.Analytics.View, Permissions.Tenant.Manage
  ],
  'CampaignManager': [
    Permissions.Campaigns.Manage, Permissions.Campaigns.View,
    Permissions.Contacts.View, Permissions.Segments.View,
    Permissions.Templates.View, Permissions.Analytics.View
  ],
  'TemplateDesigner': [
    Permissions.Templates.Manage, Permissions.Templates.View
  ],
  'ContactManager': [
    Permissions.Contacts.Manage, Permissions.Contacts.View,
    Permissions.Segments.Manage, Permissions.Segments.View
  ],
  'Analyst': [
    Permissions.Analytics.View, Permissions.Campaigns.View
  ]
};

/**
 * Maps a list of roles to a set of fine-grained permissions.
 * If Keycloak is configured to expand composite roles, it may already include
 * roles prefixed with 'permission:'. These are added directly.
 */
export function mapRolesToPermissions(roles: string[]): string[] {
  const permissions = new Set<string>();
  
  // PlatformAdmin bypasses all tenant-level permission requirements
  if (roles.some(r => r.toLowerCase() === 'platformadmin')) {
    return [Permissions.Platform.Admin];
  }

  for (const role of roles) {
    // 1. Direct permission roles from Token (Keycloak-native)
    if (role.startsWith('permission:')) {
      // Normalize to our constant format if needed (e.g., 'permission:contacts:view' -> 'Contacts.View')
      const normalized = normalizePermissionName(role);
      if (normalized) permissions.add(normalized);
      continue;
    }

    // 2. Map functional roles (Legacy/Static fallback)
    const mappedPermissions = RolePermissions[role];
    if (mappedPermissions) {
      mappedPermissions.forEach(p => permissions.add(p));
    }
  }

  return Array.from(permissions);
}

export function hasPermission(userPermissions: string[], requiredPermission: string): boolean {
  // PlatformAdmin bypasses all
  if (userPermissions.includes(Permissions.Platform.Admin)) return true;
  
  return userPermissions.includes(requiredPermission);
}

/**
 * Normalizes a Keycloak-style role (permission:contacts:view) 
 * to our app-style permission (Contacts.View).
 */
function normalizePermissionName(keycloakRole: string): string | null {
  const parts = keycloakRole.split(':');
  if (parts.length < 3) return null;

  const module = parts[1].charAt(0).toUpperCase() + parts[1].slice(1);
  const action = parts[2].charAt(0).toUpperCase() + parts[2].slice(1);
  
  return `${module}.${action}`;
}
