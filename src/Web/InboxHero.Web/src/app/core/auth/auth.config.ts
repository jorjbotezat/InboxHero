import {
  OpenIdConfiguration,
  PassedInitialConfig,
  StsConfigHttpLoader,
  StsConfigLoader
} from 'angular-auth-oidc-client';
import { defer, from, map } from 'rxjs';
import { RuntimeConfigService } from '../config/runtime-config.service';

export const AUTH_CONFIG_ID = 'inboxhero-web';

export function buildOidcConfiguration(runtimeConfig: RuntimeConfigService): OpenIdConfiguration {
  const keycloakUrl = runtimeConfig.keycloakUrl.replace(/\/+$/, '');
  return {
    configId: AUTH_CONFIG_ID,
    authority: keycloakUrl ? `${keycloakUrl}/realms/inboxhero` : '',
    redirectUrl: `${window.location.origin}/auth/callback`,
    postLogoutRedirectUri: `${window.location.origin}/login`,
    clientId: 'inboxhero-web',
    scope: 'openid profile email',
    responseType: 'code',
    silentRenew: true,
    useRefreshToken: true,
    ignoreNonceAfterRefresh: true,
    autoUserInfo: false,
    customParamsAuthRequest: { kc_locale: 'en' },
  };
}

export function createAuthConfigLoader(runtimeConfig: RuntimeConfigService): StsConfigLoader {
  const config$ = defer(() =>
    from(runtimeConfig.load()).pipe(map(() => buildOidcConfiguration(runtimeConfig)))
  );
  return new StsConfigHttpLoader(config$);
}

export const authConfig: PassedInitialConfig = {
  loader: {
    provide: StsConfigLoader,
    useFactory: createAuthConfigLoader,
    deps: [RuntimeConfigService],
  },
};
