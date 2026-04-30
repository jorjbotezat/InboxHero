import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { OidcSecurityService } from 'angular-auth-oidc-client';
import { map, take, switchMap } from 'rxjs/operators';
import { AUTH_CONFIG_ID } from './auth.config';
import { IdentityService } from './identity.service';
import { TenantStateService } from './tenant-state.service';
import { AuthorizationService } from './authorization.service';

export const tenantSelectorGuard: CanActivateFn = () => {
  const identity = inject(IdentityService);
  const tenantState = inject(TenantStateService);
  const authz = inject(AuthorizationService);
  const oidc = inject(OidcSecurityService);
  const router = inject(Router);

  return oidc.isAuthenticated$.pipe(
    switchMap(({ isAuthenticated }) => {
      if (!isAuthenticated) {
        return [router.createUrlTree(['/login'])];
      }

      // Wait for the access token to be available to ensure userContext is ready
      return oidc.getAccessToken(AUTH_CONFIG_ID).pipe(
        take(1),
        map((token) => {
          // Use the token directly to parse memberships to avoid signal race conditions
          const userContext = IdentityService.parseContext(token);
          const isPlatformAdmin = userContext?.globalRoles.some(r => r.toLowerCase() === 'platformadmin') ?? false;
          const memberships = userContext?.memberships ?? [];

          console.log('Guard Debug:', {
            hasToken: !!token,
            isPlatformAdmin,
            userContextReady: !!userContext,
            membershipsCount: memberships.length,
            activeTenantId: tenantState.activeTenantId()
          });

          // Path A: PlatformAdmins
          if (isPlatformAdmin) {
            if (tenantState.activeTenantId()) return true;
            return router.createUrlTree(['/select-tenant']);
          }
          
          // Path B: Regular Users
          if (memberships.length === 0) {
            return router.createUrlTree(['/unauthorized']); 
          }
          
          // Auto-selection is handled by the TenantStateService signal itself,
          // but we check if it resolved to anything here.
          if (!tenantState.activeTenantId()) {
            return router.createUrlTree(['/select-tenant']);
          }
          
          return true;
        })
      );
    }),
    take(1)
  );
};
