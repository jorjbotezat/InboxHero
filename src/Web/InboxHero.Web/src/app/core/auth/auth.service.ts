import { Injectable, inject } from '@angular/core';
import { OidcSecurityService } from 'angular-auth-oidc-client';
import { BehaviorSubject } from 'rxjs';
import { map, switchMap } from 'rxjs/operators';
import { AUTH_CONFIG_ID } from './auth.config';
import { environment } from '../../../environments/environment';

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
      const decoded = atob(payload.replace(/-/g, '+').replace(/_/g, '/'));
      return JSON.parse(decoded);
    } catch {
      return {};
    }
  }

  login(): void {
    this.oidc.authorize(AUTH_CONFIG_ID);
  }

  register(): void {
    const authority = `${environment.keycloakUrl}/realms/inboxhero`;
    const clientId = AUTH_CONFIG_ID;
    const redirectUri = encodeURIComponent(`${window.location.origin}/auth/callback`);
    const url = `${authority}/protocol/openid-connect/registrations?client_id=${clientId}&redirect_uri=${redirectUri}&response_type=code&scope=openid`;
    window.location.href = url;
  }

  logout(): void {
    sessionStorage.removeItem('currentTenantId');
    this.oidc.logoff(AUTH_CONFIG_ID).subscribe();
  }

  getMemberships(): MembershipClaim[] {
    const userData = this.oidc.getUserData(AUTH_CONFIG_ID) as any;
    return userData?.memberships ?? [];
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

    // Then check tenant-scoped roles from memberships
    const tenantId = this.currentTenantId();
    if (!tenantId) return false;
    const memberships = this.getMemberships();
    const membership = memberships.find(m => m.tid === tenantId);
    return membership?.roles.some(r => r.toLowerCase() === role.toLowerCase()) ?? false;
  }
}
