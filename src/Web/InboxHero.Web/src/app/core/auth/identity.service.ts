import { Injectable, inject, computed } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { OidcSecurityService } from 'angular-auth-oidc-client';
import { BehaviorSubject, map, Observable, tap } from 'rxjs';
import { AUTH_CONFIG_ID } from './auth.config';
import { UserContext, MembershipClaim } from './auth.models';

@Injectable({ providedIn: 'root' })
export class IdentityService {
  private readonly oidc = inject(OidcSecurityService);
  
  // Direct OIDC Observables to Signals
  readonly isAuthenticated = toSignal(
    this.oidc.isAuthenticated$.pipe(map(({ isAuthenticated }) => isAuthenticated)),
    { initialValue: false }
  );

  readonly accessToken = toSignal(
    this.oidc.getAccessToken(AUTH_CONFIG_ID),
    { initialValue: '' }
  );

  /** Parses the UserContext from a JWT token string synchronously */
  public static parseContext(token: string): UserContext | null {
    if (!token) return null;
    
    try {
      const payload = token.split('.')[1];
      const decoded = JSON.parse(decodeURIComponent(
        atob(payload.replace(/-/g, '+').replace(/_/g, '/'))
          .split('')
          .map(c => '%' + ('00' + c.charCodeAt(0).toString(16)).slice(-2))
          .join('')
      ));

      return {
        email: decoded['email'] ?? null,
        username: decoded['preferred_username'] ?? null,
        globalRoles: (decoded['realm_access'] as any)?.roles ?? [],
        memberships: (decoded['memberships'] as MembershipClaim[]) ?? []
      };
    } catch (e) {
      console.error('IdentityService: Failed to parse user context from token', e);
      return null;
    }
  }

  // Reactive Claims (Computed from the live token)
  readonly userContext = computed((): UserContext | null => {
    const token = this.accessToken();
    return IdentityService.parseContext(token);
  });

  readonly userData$ = this.oidc.userData$;

  /** Keep legacy subject for components still using getAccessToken() */
  private readonly _accessTokenLegacy$ = new BehaviorSubject<string>('');

  constructor() {
    // Keep legacy subject in sync
    this.oidc.getAccessToken(AUTH_CONFIG_ID).subscribe(t => this._accessTokenLegacy$.next(t ?? ''));
  }

  /** app.config.ts uses this to seed the initial token */
  setAccessToken(token: string): void {
    this._accessTokenLegacy$.next(token ?? '');
  }

  getAccessToken(): string {
    return this._accessTokenLegacy$.getValue();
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

  logout(): Observable<any> {
    return this.oidc.logoff(AUTH_CONFIG_ID);
  }

  forceRefresh(): Observable<any> {
    return this.oidc.forceRefreshSession({}, AUTH_CONFIG_ID);
  }

  currentUserEmail(): string | null {
    return this.userContext()?.email ?? null;
  }

  isAuthenticatedSync(): boolean {
    return this.isAuthenticated();
  }
}
