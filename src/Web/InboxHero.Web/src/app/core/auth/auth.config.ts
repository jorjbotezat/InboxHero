import { PassedInitialConfig } from 'angular-auth-oidc-client';
import { environment } from '../../../environments/environment';

export const AUTH_CONFIG_ID = 'inboxhero-web';

export const authConfig: PassedInitialConfig = {
  config: {
    configId: AUTH_CONFIG_ID,
    authority: `${environment.keycloakUrl}/realms/inboxhero`,
    redirectUrl: `${window.location.origin}/auth/callback`,
    postLogoutRedirectUri: `${window.location.origin}/login`,
    clientId: 'inboxhero-web',
    scope: 'openid profile email memberships',
    responseType: 'code',
    silentRenew: true,
    useRefreshToken: true,
    ignoreNonceAfterRefresh: true,
    autoUserInfo: false,
    customParamsAuthRequest: { kc_locale: 'en' },
  },
};
