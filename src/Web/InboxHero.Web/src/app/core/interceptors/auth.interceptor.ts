import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { OidcSecurityService } from 'angular-auth-oidc-client';
import { switchMap, take } from 'rxjs/operators';
import { AuthService } from '../auth/auth.service';
import { AUTH_CONFIG_ID } from '../auth/auth.config';
import { RuntimeConfigService } from '../config/runtime-config.service';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const authService = inject(AuthService);
  const oidc = inject(OidcSecurityService);
  const runtimeConfig = inject(RuntimeConfigService);
  const keycloakUrl = runtimeConfig.keycloakUrl;

  // Skip auth headers for Keycloak OIDC requests
  if (keycloakUrl && req.url.includes(keycloakUrl)) {
    return next(req);
  }

  // Always fetch the current token reactively to pick up silent renews
  return oidc.getAccessToken(AUTH_CONFIG_ID).pipe(
    take(1),
    switchMap(token => {
      if (!token) {
        return next(req);
      }

      const tenantId = authService.currentTenantId();

      const headers: Record<string, string> = {
        Authorization: `Bearer ${token}`,
      };
      if (tenantId) {
        headers['X-Tenant-Id'] = tenantId;
      }

      return next(req.clone({ setHeaders: headers }));
    })
  );
};
