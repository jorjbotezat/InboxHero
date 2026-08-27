import { Injectable, inject } from '@angular/core';
import { OidcSecurityService } from 'angular-auth-oidc-client';
import { BehaviorSubject } from 'rxjs';
import { map, switchMap } from 'rxjs/operators';
import { AUTH_CONFIG_ID } from './auth.config';

export interface MembershipClaim {
  tid: string;
  roles: TenantRole[];
}

export type TenantRole =
  | 'TenantOwner'
  | 'CampaignManager'
  | 'TemplateDesigner'
  | 'ContactManager'
  | 'Analyst';

const TENANT_ROLES: readonly TenantRole[] = [
  'TenantOwner',
  'CampaignManager',
  'TemplateDesigner',
  'ContactManager',
  'Analyst'
];

interface AccessTokenClaims {
  groups?: unknown;
  realm_access?: {
    roles?: unknown;
  };
}

/**
 * Extracts tenant memberships from the Keycloak group membership mapper's
 * `/tenants/{tenantId}/{role}` paths. Only assignable tenant roles are accepted.
 */
export function parseTenantMemberships(groups: unknown): MembershipClaim[] {
  if (!Array.isArray(groups)) {
    return [];
  }

  const memberships = new Map<string, Set<TenantRole>>();

  for (const group of groups) {
    if (typeof group !== 'string') {
      continue;
    }

    const segments = group.split('/');
    if (
      segments.length !== 4 ||
      segments[0] !== '' ||
      segments[1] !== 'tenants' ||
      !isPathSegment(segments[2]) ||
      !isTenantRole(segments[3])
    ) {
      continue;
    }

    const tenantId = segments[2];
    const role = segments[3];
    const roles = memberships.get(tenantId) ?? new Set<TenantRole>();
    roles.add(role);
    memberships.set(tenantId, roles);
  }

  return Array.from(memberships, ([tid, roles]) => ({
    tid,
    roles: Array.from(roles)
  }));
}

function isPathSegment(value: string): boolean {
  return value.length > 0 && value.trim() === value;
}

function isTenantRole(value: string): value is TenantRole {
  return TENANT_ROLES.some(role => role === value);
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly oidc = inject(OidcSecurityService);
  private readonly _accessToken$ = new BehaviorSubject<string>('');

  readonly isAuthenticated$ = this.oidc.isAuthenticated$.pipe(
    map(({ isAuthenticated }) => isAuthenticated)
  );

  readonly userData$ = this.oidc.userData$;

  constructor() {
    // In v21, getAccessToken(configId) returns Observable<string>.
    // Keep local BehaviorSubject in sync so we can serve the token synchronously.
    this.oidc.isAuthenticated$.pipe(
      switchMap(({ isAuthenticated }) =>
        isAuthenticated
          ? this.oidc.getAccessToken(AUTH_CONFIG_ID)
          : ['' as string]
      )
    ).subscribe(token => this._accessToken$.next(token ?? ''));
  }

  /** Called by APP_INITIALIZER with the token returned by checkAuth(). */
  setAccessToken(token: string): void {
    this._accessToken$.next(token ?? '');
  }

  getAccessToken(): string {
    return this._accessToken$.getValue();
  }

  private getAccessTokenClaims(): AccessTokenClaims {
    const token = this.getAccessToken();
    if (!token) return {};
    try {
      const payload = token.split('.')[1];
      if (!payload) return {};
      const decoded = atob(payload.replace(/-/g, '+').replace(/_/g, '/'));
      const claims: unknown = JSON.parse(decoded);
      return isAccessTokenClaims(claims) ? claims : {};
    } catch {
      return {};
    }
  }

  login(): void {
    this.oidc.authorize(AUTH_CONFIG_ID);
  }

  logout(): void {
    sessionStorage.removeItem('currentTenantId');
    this.oidc.logoff(AUTH_CONFIG_ID).subscribe();
  }

  getMemberships(): MembershipClaim[] {
    return parseTenantMemberships(this.getAccessTokenClaims().groups);
  }

  currentTenantId(): string | null {
    // Returns stored tenant ID (set after tenant selection)
    return sessionStorage.getItem('currentTenantId');
  }

  setCurrentTenantId(tenantId: string): void {
    sessionStorage.setItem('currentTenantId', tenantId);
  }

  hasRole(role: string): boolean {
    const claims = this.getAccessTokenClaims();
    if (role.toLowerCase() === 'platformadmin') {
      return getRealmRoles(claims).some(realmRole =>
        realmRole.toLowerCase() === 'platformadmin'
      );
    }

    const tenantId = this.currentTenantId();
    if (!tenantId) return false;
    const memberships = this.getMemberships();
    const membership = memberships.find(m => m.tid === tenantId);
    return membership?.roles.some(r => r.toLowerCase() === role.toLowerCase()) ?? false;
  }
}

function isAccessTokenClaims(value: unknown): value is AccessTokenClaims {
  return typeof value === 'object' && value !== null;
}

function getRealmRoles(claims: AccessTokenClaims): string[] {
  const roles = claims.realm_access?.roles;
  return Array.isArray(roles)
    ? roles.filter((role): role is string => typeof role === 'string')
    : [];
}
