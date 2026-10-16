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
      if (!isAuthenticated) {
        return router.createUrlTree(['/login']);
      }

      const isPlatformAdmin = authService.hasRole('PlatformAdmin');
      const memberships = authService.getMemberships();

      // PlatformAdmins must select a tenant via /select-tenant
      if (isPlatformAdmin) {
        if (authService.currentTenantId()) {
          return true;
        }
        return router.createUrlTree(['/select-tenant']);
      }

      // Regular user with 0 tenant memberships -> redirect /unauthorized
      if (memberships.length === 0) {
        return router.createUrlTree(['/unauthorized']);
      }

      // Single tenant membership -> auto-select if no tenant is set
      if (memberships.length === 1) {
        authService.setCurrentTenantId(memberships[0].tid);
        return true;
      }

      // Multiple memberships without active tenant or selected tenant is not in memberships
      const currentTid = authService.currentTenantId();
      if (!currentTid || !memberships.some(m => m.tid.toLowerCase() === currentTid.toLowerCase())) {
        return router.createUrlTree(['/select-tenant']);
      }

      return true;
    })
  );
};

