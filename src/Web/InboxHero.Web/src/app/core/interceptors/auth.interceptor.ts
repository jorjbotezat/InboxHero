import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { IdentityService } from '../auth/identity.service';
import { TenantStateService } from '../auth/tenant-state.service';

/**
 * Interceptor that adds the JWT Bearer token and the current Tenant ID to outgoing requests.
 * Only applies to internal API requests to avoid CORS issues with Identity Providers (Keycloak).
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  // Skip interceptor for external requests (like Keycloak OIDC endpoints)
  const isInternalRequest = req.url.startsWith('/') || req.url.includes('localhost:5000') || req.url.includes('localhost:5001');
  
  if (!isInternalRequest) {
    return next(req);
  }

  const identity = inject(IdentityService);
  const tenantState = inject(TenantStateService);

  const token = identity.getAccessToken();
  const tenantId = tenantState.activeTenantId();

  let headers = req.headers;

  if (token) {
    headers = headers.set('Authorization', `Bearer ${token}`);
  }

  if (tenantId) {
    headers = headers.set('X-Tenant-Id', tenantId);
  }

  const authReq = req.clone({ headers });
  return next(authReq);
};
