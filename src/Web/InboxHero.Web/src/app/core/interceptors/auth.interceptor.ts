import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { AuthService } from '../auth/auth.service';
import { environment } from '../../../environments/environment';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const authService = inject(AuthService);
  const token = authService.getAccessToken();
  const tenantId = authService.currentTenantId();

  // Skip auth headers for Keycloak OIDC requests to prevent token endpoint breakage
  const keycloakUrl = environment.keycloakUrl;
  if (!token || req.url.includes(keycloakUrl)) {
    return next(req);
  }

  const headers: Record<string, string> = {
    Authorization: `Bearer ${token}`,
  };
  if (tenantId) {
    headers['X-Tenant-Id'] = tenantId;
  }

  return next(req.clone({ setHeaders: headers }));
};
