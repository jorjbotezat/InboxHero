import { Injectable, inject, computed, Signal } from '@angular/core';
import { IdentityService } from './identity.service';
import { TenantStateService } from './tenant-state.service';
import { Permissions } from './permissions';
import { mapRolesToPermissions, hasPermission } from './permission-mapper';

@Injectable({ providedIn: 'root' })
export class AuthorizationService {
  private readonly identity = inject(IdentityService);
  private readonly tenantState = inject(TenantStateService);

  /**
   * Resolved permissions for the current user and active tenant.
   */
  readonly permissions = computed(() => {
    const context = this.identity.userContext();
    if (!context) return [];

    const tid = this.tenantState.activeTenantId();
    const membership = context.memberships.find(m => m.tid === tid);
    
    const roles = [...context.globalRoles];
    if (membership) {
      roles.push(...membership.roles);
    }

    return mapRolesToPermissions(roles);
  });

  /**
   * Reactive signal indicating if the user has a specific permission.
   */
  hasPermission(permission: string): Signal<boolean> {
    return computed(() => hasPermission(this.permissions(), permission));
  }

  // Helper signals for common policies refactored to use permissions
  readonly isPlatformAdmin = this.hasPermission(Permissions.Platform.Admin);
  readonly isTenantOwner = this.hasPermission(Permissions.Tenant.Manage);
  readonly canManageCampaigns = this.hasPermission(Permissions.Campaigns.Manage);
  readonly canViewCampaigns = this.hasPermission(Permissions.Campaigns.View);
  readonly canManageTemplates = this.hasPermission(Permissions.Templates.Manage);
  readonly canViewTemplates = this.hasPermission(Permissions.Templates.View);
  readonly canManageContacts = this.hasPermission(Permissions.Contacts.Manage);
  readonly canViewContacts = this.hasPermission(Permissions.Contacts.View);
  readonly canManageSegments = this.hasPermission(Permissions.Segments.Manage);
  readonly canViewSegments = this.hasPermission(Permissions.Segments.View);
  readonly canViewAnalytics = this.hasPermission(Permissions.Analytics.View);
  
  // Legacy alias for Analyst
  readonly isAnalyst = this.canViewAnalytics;

  /**
   * Helper for the Sidebar to decide which items to show based on roles.
   * Still useful for debugging or complex cases.
   */
  readonly authorizedRoles = computed(() => {
    const context = this.identity.userContext();
    if (!context) return [];

    const tid = this.tenantState.activeTenantId();
    const membership = context.memberships.find(m => m.tid === tid);
    
    const roles = new Set<string>(context.globalRoles.map(r => r.toLowerCase()));
    if (membership) {
      membership.roles.forEach(r => roles.add(r.toLowerCase()));
    }

    return Array.from(roles);
  });
}
