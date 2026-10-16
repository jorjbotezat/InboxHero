import { Injectable, inject } from '@angular/core';
import { OidcSecurityService, LoginResponse } from 'angular-auth-oidc-client';
import { BehaviorSubject, Observable } from 'rxjs';
import { map, switchMap, tap } from 'rxjs/operators';
import { AUTH_CONFIG_ID } from './auth.config';

export interface MembershipClaim {
  tid: string;
  roles: string[];
}

const CANONICAL_ROLES: Record<string, string> = {
  tenantowner: 'TenantOwner',
  campaignmanager: 'CampaignManager',
  templatedesigner: 'TemplateDesigner',
  contactmanager: 'ContactManager',
  analyst: 'Analyst'
};

const GUID_REGEX = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const POST_LOGIN_RETURN_URL_KEY = 'postLoginReturnUrl';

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

  private getAccessTokenClaims(): Record<string, any> {
    const token = this.getAccessToken();
    if (!token) return {};
    try {
      const payload = token.split('.')[1];
      const decoded = atob(payload.replace(/-/g, '+').replace(/_/g, '/'));
      return JSON.parse(decoded);
    } catch {
      return {};
    }
  }

  login(returnUrl?: string): void {
    if (returnUrl?.startsWith('/auth/accept-invitation?')) {
      sessionStorage.setItem(POST_LOGIN_RETURN_URL_KEY, returnUrl);
    }

    this.oidc.authorize(AUTH_CONFIG_ID);
  }

  consumePostLoginReturnUrl(): string | null {
    const returnUrl = sessionStorage.getItem(POST_LOGIN_RETURN_URL_KEY);
    sessionStorage.removeItem(POST_LOGIN_RETURN_URL_KEY);

    return returnUrl?.startsWith('/auth/accept-invitation?') ? returnUrl : null;
  }

  logout(): void {
    sessionStorage.removeItem('currentTenantId');
    this.oidc.logoff(AUTH_CONFIG_ID).subscribe();
  }

  /**
   * Force refresh the OIDC session and tokens.
   */
  forceRefresh(): Observable<LoginResponse> {
    return this.oidc.forceRefreshSession(undefined, AUTH_CONFIG_ID).pipe(
      tap(res => {
        if (res?.accessToken) {
          this.setAccessToken(res.accessToken);
        }
      })
    );
  }

  /**
   * Parse Keycloak JWT groups claim array (/tenants/{tenantId}/{role}) into MembershipClaim[].
   */
  private parseGroups(groups: unknown): MembershipClaim[] {
    if (!Array.isArray(groups)) return [];
    const tenantRolesMap = new Map<string, Set<string>>();

    for (const groupPath of groups) {
      if (typeof groupPath !== 'string') continue;
      const segments = groupPath.split('/');
      // Path must be strictly /tenants/{tenantId}/{role} -> ['', 'tenants', '{tenantId}', '{role}']
      if (
        segments.length !== 4 ||
        segments[0].length !== 0 ||
        segments[1].toLowerCase() !== 'tenants'
      ) {
        continue;
      }

      const tenantId = segments[2];
      if (!GUID_REGEX.test(tenantId)) {
        continue;
      }

      const rawRole = segments[3];
      const canonicalRole = CANONICAL_ROLES[rawRole.toLowerCase()];
      if (!canonicalRole) {
        continue;
      }

      const normalizedTid = tenantId.toLowerCase();
      if (!tenantRolesMap.has(normalizedTid)) {
        tenantRolesMap.set(normalizedTid, new Set<string>());
      }
      tenantRolesMap.get(normalizedTid)!.add(canonicalRole);
    }

    return Array.from(tenantRolesMap.entries()).map(([tid, rolesSet]) => ({
      tid,
      roles: Array.from(rolesSet)
    }));
  }

  getMemberships(): MembershipClaim[] {
    const claims = this.getAccessTokenClaims();
    if (claims && claims['groups']) {
      const parsed = this.parseGroups(claims['groups']);
      if (parsed.length > 0) {
        return parsed;
      }
    }

    // Also check userData?.groups or legacy userData?.memberships
    const userData = this.oidc.getUserData(AUTH_CONFIG_ID) as any;
    if (userData?.groups) {
      const parsed = this.parseGroups(userData.groups);
      if (parsed.length > 0) {
        return parsed;
      }
    }

    if (Array.isArray(userData?.memberships)) {
      return userData.memberships;
    }

    return [];
  }

  currentTenantId(): string | null {
    // Returns stored tenant ID (set after tenant selection)
    return sessionStorage.getItem('currentTenantId');
  }

  setCurrentTenantId(tenantId: string): void {
    sessionStorage.setItem('currentTenantId', tenantId);
  }

  hasRole(role: string): boolean {
    // realm_access.roles is in the ACCESS token, not the ID token / userData
    const claims = this.getAccessTokenClaims();
    const realmRoles: string[] = (claims['realm_access'] as any)?.roles ?? [];
    if (realmRoles.some(r => r.toLowerCase() === role.toLowerCase())) {
      return true;
    }

    // Then check tenant-scoped roles from memberships for currentTenantId
    const tenantId = this.currentTenantId();
    if (!tenantId) return false;
    const memberships = this.getMemberships();
    const membership = memberships.find(m => m.tid.toLowerCase() === tenantId.toLowerCase());
    return membership?.roles.some(r => r.toLowerCase() === role.toLowerCase()) ?? false;
  }
}
