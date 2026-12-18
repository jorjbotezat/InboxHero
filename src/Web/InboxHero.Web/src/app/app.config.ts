import { ApplicationConfig, inject, provideAppInitializer, provideZonelessChangeDetection } from '@angular/core';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { provideHttpClient, withInterceptors, withXhr } from '@angular/common/http';
import { OidcSecurityService, provideAuth } from 'angular-auth-oidc-client';
import { firstValueFrom, take } from 'rxjs';

import { routes } from './app.routes';
import { apiInterceptor } from './core/interceptors/api.interceptor';
import { authInterceptor } from './core/interceptors/auth.interceptor';
import { errorInterceptor } from './core/interceptors/error.interceptor';
import { authConfig, AUTH_CONFIG_ID } from './core/auth/auth.config';
import { AuthService } from './core/auth/auth.service';
import { RuntimeConfigService } from './core/config/runtime-config.service';

export const appConfig: ApplicationConfig = {
  providers: [
    provideZonelessChangeDetection(),
    provideRouter(routes, withComponentInputBinding()),
    provideAuth(authConfig),
    provideHttpClient(withXhr(), withInterceptors([apiInterceptor, authInterceptor, errorInterceptor])),
    // Load runtime config (/assets/config.json) before bootstrapping OIDC auth state
    // so the Keycloak authority is resolved prior to checkAuth() and route guards.
    provideAppInitializer(async () => {
      const runtimeConfig = inject(RuntimeConfigService);
      const oidc = inject(OidcSecurityService);
      const authService = inject(AuthService);

      await runtimeConfig.load();

      const result = await firstValueFrom(oidc.checkAuth(undefined, AUTH_CONFIG_ID).pipe(take(1)));
      // Eagerly seed the local token so guards can read it synchronously.
      // (In v21+, getAccessToken(configId) returns Observable, not string.)
      if (result.accessToken) {
        authService.setAccessToken(result.accessToken);
      }
    }),
  ]
};
