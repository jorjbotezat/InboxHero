import { Injectable, inject } from '@angular/core';
import { OidcSecurityService } from 'angular-auth-oidc-client';
import { BehaviorSubject, map, Observable, tap } from 'rxjs';
import { switchMap } from 'rxjs/operators';
import { AUTH_CONFIG_ID } from './auth.config';

export interface MembershipClaim {
  tid: string;
  roles: string[];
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

  private getAccessTokenClaims(): Record<string, any> {
    const token = this.getAccessToken();
    if (!token) return {};
    try {
      const payload = token.split('.')[1];
      // Unicode-safe base64 decoding
      const decoded = decodeURIComponent(
        atob(payload.replace(/-/g, '+').replace(/_/g, '/'))
          .split('')
          .map(c => '%' + ('00' + c.charCodeAt(0).toString(16)).slice(-2))
          .join('')
      );
      return JSON.parse(decoded);
    } catch {
      return {};
    }
  }

  login(): void {
    this.oidc.authorize(AUTH_CONFIG_ID);
  }

  loginForInvitation(token: string, email: string): void {
    this.oidc.authorize(AUTH_CONFIG_ID, {
      redirectUrl: `${window.location.origin}/auth/accept-invitation?token=${encodeURIComponent(token)}`,
      customParams: {
        kc_locale: 'en',
        login_hint: email,
        prompt: 'login'
      }
    });
  }

  logout(): void {
    sessionStorage.removeItem('currentTenantId');
    this.oidc.logoff(AUTH_CONFIG_ID).subscribe();
  }

  forceRefreshSession(): Observable<void> {
    return this.oidc.forceRefreshSession({}, AUTH_CONFIG_ID).pipe(
      tap(result => this.setAccessToken(result.accessToken ?? '')),
      map(() => void 0)
    );
  }

  getMemberships(): MembershipClaim[] {
    const userData = this.oidc.getUserData(AUTH_CONFIG_ID) as any;
    if (userData?.memberships) {
      return userData.memberships;
    }

    // Fallback: Check access token claims if not in ID token
    const claims = this.getAccessTokenClaims();
    return claims['memberships'] ?? [];
  }

  currentTenantId(): string | null {
    // Returns stored tenant ID (set after tenant selection)
    return sessionStorage.getItem('currentTenantId');
  }

  setCurrentTenantId(tenantId: string): void {
    sessionStorage.setItem('currentTenantId', tenantId);
  }

  currentUserEmail(): string | null {
    const userData = this.oidc.getUserData(AUTH_CONFIG_ID) as any;
    return userData?.email ?? null;
  }

  isAuthenticatedSync(): boolean {
    return this.getAccessToken().length > 0;
  }

  hasRole(role: string): boolean {
    // 1. Check Global Realm Roles (e.g. PlatformAdmin)
    // realm_access.roles is in the ACCESS token, not the ID token / userData
    const claims = this.getAccessTokenClaims();
    const realmRoles: string[] = (claims['realm_access'] as any)?.roles ?? [];
    
    // Exact match for requested role
    if (realmRoles.some(r => r.toLowerCase() === role.toLowerCase())) {
      return true;
    }

    // Super-user bypass: PlatformAdmin effectively has all roles
    if (realmRoles.some(r => r.toLowerCase() === 'platformadmin')) {
      return true;
    }

    // 2. Check Tenant-Scoped Roles (from the memberships claim)
    const tenantId = this.currentTenantId();
    if (!tenantId) return false;

    const memberships = this.getMemberships();
    const membership = memberships.find(m => m.tid === tenantId);
    return membership?.roles.some(r => r.toLowerCase() === role.toLowerCase()) ?? false;
  }
}
