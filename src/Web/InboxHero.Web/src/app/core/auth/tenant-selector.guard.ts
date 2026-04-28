import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';
import { OidcSecurityService } from 'angular-auth-oidc-client';
import { map, take } from 'rxjs/operators';

export const tenantSelectorGuard: CanActivateFn = () => {
  const authService = inject(AuthService);
  const oidc = inject(OidcSecurityService);
  const router = inject(Router);

  return oidc.isAuthenticated$.pipe(
    take(1),
    map(({ isAuthenticated }) => {
      if (!isAuthenticated) return router.createUrlTree(['/login']);

      const isPlatformAdmin = authService.hasRole('PlatformAdmin');
      const memberships = authService.getMemberships();

      // Path A: PlatformAdmins
      // They must select a tenant via /select-tenant to Pick one to act upon
      if (isPlatformAdmin) {
        if (authService.currentTenantId()) return true;
        return router.createUrlTree(['/select-tenant']);
      }
      
      // Path B: Regular Users
      if (memberships.length === 0) {
        // Authenticated but no tenants? Show unauthorized instead of /login to avoid loops
        return router.createUrlTree(['/unauthorized']); 
      }
      
      if (memberships.length === 1) {
        authService.setCurrentTenantId(memberships[0].tid);
        return true;
      }
      
      if (!authService.currentTenantId()) {
        return router.createUrlTree(['/select-tenant']);
      }
      
      return true;
    })
  );
};
