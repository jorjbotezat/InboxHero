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

### 2026-editorconfig-review — EditorConfig Code Style Rules Security Review

**Date:** Current session  
**Branch:** `chore/editorconfig-rules`  
**Scope:** Code style enforcement changes (braces, primary constructors, static field naming) + migrations exclusion rule

**Key findings:**

1. **Zero security-relevant logic changes.** All changes are cosmetic formatting:
   - Single-line `if` statements now have explicit braces (`if (x) return;` → `if (x) { return; }`)
   - Constructors converted to primary constructor syntax (field injection parameter lists)
   - UTF-8 BOM markers added to files (namespace line changed from `namespace X;` to `namespace X;`)
   
2. **Tracking endpoints unchanged.** `TrackOpenEndpoint.cs` and `TrackClickEndpoint.cs` still:
   - Call `signer.VerifyOpenSignature()` / `signer.VerifyClickSignature()` with identical conditions
   - Return tracking pixel / BadRequest on signature mismatch
   - Retain `[AllowAnonymous]` attributes (expected for email client tracking)

3. **HMAC signing logic intact.** Both `TrackingUrlSigner.cs` (AnalyticsService and EmailSendingService):
   - Still throw `InvalidOperationException` if `TrackingSignatureSecret` is missing in non-dev environments
   - HMAC-SHA256 signature computation unchanged
   - Shared secret requirement preserved

4. **IP anonymization unchanged.** `IpHashHelper.cs` still hashes IP addresses with HMAC-SHA256 before storage (GDPR-compliant).

5. **Auth transformation logic preserved.** `KeycloakRolesClaimsTransformation.cs` still extracts `realm_access.roles` from JWT and maps to `ClaimTypes.Role`. No weakening of role enforcement.

6. **Tenant middleware security gates unchanged.** `TenantMiddleware.cs`:
   - `ShouldSkip()` logic identical — still checks `[AllowAnonymous]` and infrastructure endpoints
   - No new bypass paths introduced
   - Still validates `X-Tenant-Id` header and membership claims

7. **Invitation flow unchanged.** `Invitation.cs` — `Accept()`, `Revoke()` guard clauses unchanged (formatting only).

8. **Keycloak admin token handling unchanged.** `KeycloakAdminTokenCache.cs` and `KeycloakAdminTokenHandler.cs` converted to primary constructors, no logic changes. Token caching and DelegatingHandler auth injection still identical.

9. **EditorConfig changes reviewed:**
   - Removed `s_` prefix rule for static fields (acknowledges existing inconsistency, prevents churn)
   - `CA2201` (reserved exception types) downgraded from `warning` to `suggestion` — **low risk**, allows `throw new Exception()` in quick prototypes without blocking build
   - `IDE0005` (unused usings) disabled — **noted as temporary** until `GenerateDocumentationFile=true`, prevents Roslyn error cascade
   - `[**/Migrations/**.cs]` marked as `generated_code = true` — **correct**, EF migrations should not trigger style warnings

**Verdict:** ✅ **APPROVED** — no security issues. This is a pure code style refactor with zero functional changes to authentication, authorization, HMAC verification, IP anonymization, tenant isolation, or tracking endpoint logic.
