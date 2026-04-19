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
      const isPlatformAdmin = authService.hasRole('PlatformAdmin');
      const memberships = authService.getMemberships();
      if (!isAuthenticated) return router.createUrlTree(['/login']);

      // PlatformAdmins must select a tenant via /select-tenant
      if (isPlatformAdmin) {
        if (authService.currentTenantId()) return true;
        return router.createUrlTree(['/select-tenant']);
      }
      
      if (memberships.length === 0) return router.createUrlTree(['/login']);
      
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
