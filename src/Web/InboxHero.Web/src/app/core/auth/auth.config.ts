import { PassedInitialConfig } from 'angular-auth-oidc-client';
import { environment } from '../../../environments/environment';

export const authConfig: PassedInitialConfig = {
  config: {
    authority: `${environment.keycloakUrl}/realms/inboxhero`,
    redirectUrl: `${window.location.origin}/auth/callback`,
    postLogoutRedirectUri: `${window.location.origin}/login`,
    clientId: 'inboxhero-web',
    scope: 'openid profile email',
    responseType: 'code',
    silentRenew: true,
    useRefreshToken: true,
    ignoreNonceAfterRefresh: true,
    customParamsAuthRequest: { kc_locale: 'en' },
    unauthorizedRoute: '/login',
    forbiddenRoute: '/login',
  },
};
