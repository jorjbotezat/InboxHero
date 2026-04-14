import { Injectable, inject } from '@angular/core';
import { OidcSecurityService } from 'angular-auth-oidc-client';
import { map } from 'rxjs/operators';

export interface MembershipClaim {
  tid: string;
  roles: string[];
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly oidc = inject(OidcSecurityService);

  readonly isAuthenticated$ = this.oidc.isAuthenticated$.pipe(
    map(({ isAuthenticated }) => isAuthenticated)
  );

  readonly userData$ = this.oidc.userData$;

  getAccessToken(): string {
    const token = this.oidc.getAccessToken();
    return typeof token === 'string' ? token : '';
  }

  login(): void {
    this.oidc.authorize();
  }

  logout(): void {
    sessionStorage.removeItem('currentTenantId');
    this.oidc.logoff().subscribe();
  }

  getMemberships(): MembershipClaim[] {
    // userData is a signal or property, not an observable for synchronous access
    const userData = this.oidc.getUserData() as any;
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
    const userData = this.oidc.getUserData() as any;
    
    // Check realm roles first (PlatformAdmin is a realm role)
    const realmRoles: string[] = userData?.realm_access?.roles ?? [];
    if (realmRoles.some(r => r.toLowerCase() === role.toLowerCase())) {
      return true;
    }
    
    // Then check tenant-scoped roles
    const tenantId = this.currentTenantId();
    if (!tenantId) return false;
    const memberships = this.getMemberships();
    const membership = memberships.find(m => m.tid === tenantId);
    return membership?.roles.some(r => r.toLowerCase() === role.toLowerCase()) ?? false;
  }
}
