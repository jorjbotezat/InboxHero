# History — Security

> Learnings and context accumulated from working on InboxHero.

*No history recorded yet. This file will be updated as the agent works on the project.*

## Learnings

### 2026-auth-keycloak-review — Keycloak/OIDC Auth Refactor Security Review

**Date:** Current session  
**Scope:** `KeycloakRolesClaimsTransformation`, `AuthServiceCollectionExtensions`, `auth.service.ts`, `auth.interceptor.ts`, `tenant-selector.guard.ts`, `auth-callback.component.ts`, `environment.ts`, `realm-export.json`

**Key findings:**

1. **Client-side JWT decoding via `atob()` is safe** for UI routing decisions. The access token is already in memory, cryptographically signed by Keycloak. Reading its claims doesn't grant any privilege — the backend validates the signature independently.

2. **`BehaviorSubject` token storage (memory) is the correct pattern** for access tokens. Better than localStorage (persistent, cross-session, accessible to all scripts). OIDC library manages session persistence separately.

3. **`setAccessToken()` being public is low-risk in practice.** The HTTP interceptor fetches the bearer token directly from `oidc.getAccessToken()`, not from the BehaviorSubject. A poisoned BehaviorSubject can only affect client-side routing/UI state, not actual API calls.

4. **Real issue found: `platformAdminTenantId` is absent from `environment.prod.ts`.** If the `fileReplacements` decision is ever implemented (it currently isn't — angular.json has no fileReplacements), PlatformAdmin users in production would send no `X-Tenant-Id` header and receive 403s from the backend.

5. **Debug `console.log()` calls in `auth-callback.component.ts` and `tenant-selector.guard.ts` leak membership/tenant IDs to browser DevTools.** Not a secret, but production debug logs are bad hygiene.

6. **Audience mapper (`inboxhero-api-audience`) is a positive security improvement** — closes the audience confusion vector where SPA-issued tokens could be replayed against other resource servers that don't check `aud`.

7. **`bearerOnly: false` with `standardFlowEnabled: false + directAccessGrantsEnabled: false + serviceAccountsEnabled: false`** is the correct Keycloak 26 equivalent. Aligns with team decision (2026-04-07).

8. **`requireHttpsMetadata = !IsDevelopment()` is correct** — HTTPS enforced in production, relaxed only in dev where Keycloak runs on plain HTTP.

**Confirmed team decisions followed:**
- PlatformAdmin role sourced from `realm_access.roles` (signed JWT claim), not memberships ✅
- `bearerOnly` removed, replaced with explicit flow flags ✅
