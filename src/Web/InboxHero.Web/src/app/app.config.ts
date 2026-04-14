import { APP_INITIALIZER, ApplicationConfig, inject, provideZonelessChangeDetection } from '@angular/core';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideAnimationsAsync } from '@angular/platform-browser/animations/async';
import { OidcSecurityService, provideAuth } from 'angular-auth-oidc-client';
import { take } from 'rxjs';

import { routes } from './app.routes';
import { apiInterceptor } from './core/interceptors/api.interceptor';
import { authInterceptor } from './core/interceptors/auth.interceptor';
import { errorInterceptor } from './core/interceptors/error.interceptor';
import { authConfig } from './core/auth/auth.config';

export const appConfig: ApplicationConfig = {
  providers: [
    provideZonelessChangeDetection(),
    provideRouter(routes, withComponentInputBinding()),
    provideAuth(authConfig),
    provideHttpClient(withInterceptors([apiInterceptor, authInterceptor, errorInterceptor])),
    provideAnimationsAsync(),
    // Bootstrap OIDC auth state before the router evaluates any guard.
    // Without this, isAuthenticated$ starts as false on page-refresh and the
    // auth guard's take(1) immediately redirects every protected route to /login.
    {
      provide: APP_INITIALIZER,
      useFactory: () => {
        const oidc = inject(OidcSecurityService);
        return () => oidc.checkAuth().pipe(take(1));
      },
      multi: true,
    },
  ]
};
