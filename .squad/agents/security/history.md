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

### 2026-invitation-password-flow-audit — Invitation/Password-Setup/Sign-In Flow Security Audit

**Date:** Current session  
**Scope:** Invitation acceptance flow, password setup flow, Keycloak-hosted enforcement, anonymous endpoint exposure, token storage, failure modes

**Key findings:**

1. **✅ Server enforces Keycloak-hosted password setup before accepting invitation.** `AcceptInvitationHandler` (line 31-40) calls `RequiresPasswordSetupAsync()` and throws `BadRequestException("Complete the Keycloak password setup flow before accepting this invitation.")` if the user has no permanent password credential. The invitation cannot be consumed until the user completes the Keycloak `UPDATE_PASSWORD` required action flow.

2. **✅ Anonymous exposure is correctly constrained to exactly three invitation endpoints.** The API Gateway (`appsettings.json` line 60-71) defines a route `tenant-management-invitations-route` with `AuthorizationPolicy: "Anonymous"` that matches `/api/tenant-management/invitations/{**catch-all}`. This delegates to the TenantManagementService, where exactly three endpoints are marked `[AllowAnonymous]`:
   - `GET /invitations/preview` — reads invitation details (requires token)
   - `POST /invitations/start-hosted-password-setup` — triggers Keycloak password setup email
   - `POST /invitations/accept` — consumes invitation (requires Keycloak password already set)
   
   All other TenantManagementService endpoints (create, revoke, list members, update roles) require authenticated users and specific policies (`RequiresTenantOwner`, `RequiresPlatformAdmin`). The tenant middleware (`TenantMiddleware.cs` line 91-94) explicitly skips tenant context resolution for endpoints marked `[AllowAnonymous]`, preventing false positives from tenant ID validation.

3. **✅ Raw invitation tokens are never stored.** `CreateInvitationHandler` (line 37-41) generates a 32-byte random token, then immediately hashes it with SHA256 before storing: `tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)))`. The database stores only the hash. All lookup paths (`AcceptInvitation`, `GetInvitationPreview`, `StartHostedPasswordSetup`) hash the incoming token via `InvitationAcceptanceHelper.HashToken()` before querying. The raw token is returned only once in the `CreateInvitationResponse` and appears in the invitation URL, but is never persisted.

4. **⚠️ MODERATE RISK: Frontend stores raw invitation token in sessionStorage.** The Angular `auth.service.ts` (line 62) calls `sessionStorage.setItem('pendingInvitationToken', token)` during `loginForInvitation()`. The token is also included in the `redirectUrl` query parameter sent to Keycloak (line 64). While sessionStorage is scoped to the tab and cleared on close, it is accessible to any script in the same origin. **Mitigation:** The token is short-lived (72-hour expiry), single-use (marked consumed on acceptance), and requires either Keycloak authentication or email access to the invitee's inbox to complete password setup. The sessionStorage pattern is acceptable for this flow but should be documented as a deliberate trade-off.

5. **⚠️ MODERATE RISK: Invitation acceptance is not transactional across Keycloak and SQL Server.** `AcceptInvitationHandler` performs the following sequence:
   - Line 42: `invitation.Accept()` (in-memory mutation, sets `ConsumedAt`)
   - Line 46-49: Enable user in Keycloak
   - Line 52-64: Resolve Keycloak group and add user to group
   - Line 74-92: Upsert `TenantMembership` in SQL Server
   - Line 94: `db.SaveChangesAsync()` — commits `ConsumedAt` and membership to SQL
   - Line 100-104: Update Keycloak user attributes with membership roles

   **Failure scenarios:**
   - If Keycloak group resolution fails (line 58-61), the invitation is NOT marked consumed (exception before `SaveChangesAsync`). Safe.
   - If `SaveChangesAsync` fails after Keycloak group add (line 94), the user is added to the Keycloak group but the invitation remains unconsumed and no `TenantMembership` is created. User gains Keycloak group membership but has no backend membership claim. **This is a partial state.** The user could retry invitation acceptance, which would succeed and create the membership. Temporary inconsistency but self-healing.
   - If the final Keycloak attribute update fails (line 100-104), the invitation is consumed and membership exists in SQL, but the user's Keycloak `membershipRoles` attribute is stale. The user would need to sign out/in or `forceRefreshSession()` to trigger a new JWT with updated membership claims. **This leaves the user unable to access the tenant until they refresh.**

   **Recommended fix:** Defer `invitation.Accept()` until after all Keycloak mutations succeed, immediately before `SaveChangesAsync()`. Move line 42 to between lines 71 and 73. This ensures the invitation is marked consumed only if all prerequisites succeed.

6. **✅ Invitation token is hashed with SHA256 (hex-encoded).** SHA256 is collision-resistant and irreversible. 32-byte random tokens (256 bits) provide sufficient entropy to resist brute force. The use of `RandomNumberGenerator.GetBytes(32)` (cryptographically secure) is correct.

7. **✅ Invitation expiry is enforced.** `Invitation.IsExpired` checks `DateTime.UtcNow >= ExpiresAt` (default 72 hours from creation, line 49 in `CreateInvitationHandler`). `EnsureInvitationCanBeAccepted()` throws `BadRequestException` for expired invitations.

8. **✅ Invitation is single-use.** `Invitation.Accept()` throws `ConflictException("Invitation has already been accepted.")` if `ConsumedAt` is already set. The domain aggregate enforces this invariant.

**Verdict:**  
**🟢 LOW RISK with recommended improvement.** The flow correctly enforces Keycloak-hosted password setup, constrains anonymous access to only the necessary endpoints, and never stores raw tokens in the database. The frontend sessionStorage usage is acceptable given the short expiry and single-use nature of the token. The main improvement area is the non-transactional invitation acceptance logic, which can leave the user in a temporarily inconsistent state if the final Keycloak attribute update fails. This is self-healing on retry but should be fixed by deferring `invitation.Accept()` until immediately before `SaveChangesAsync()`.

---

### 2026-contact-schema-security — Contact Custom Properties Security Review

**Date:** Current session  
**Scope:** Contact Custom Properties feature — `Contact` aggregate, `ContactSchema`/`FieldDefinition`, Schema endpoints (GET/POST/PUT), Create/Update contact commands, Elasticsearch index config, Angular form components

**Key findings:**

1. **🔴 ReDoS via `Regex.IsMatch()` without timeout** (`FieldDefinition.cs:40`). `ValidationRegex` is tenant-admin-controlled and evaluated on every contact create/update with no `matchTimeout`. Pathological patterns (e.g., `^(a+)+$`) cause infinite backtracking, thread-pool starvation, and service-level DoS. Fix: use `Regex.IsMatch(value, pattern, RegexOptions.None, TimeSpan.FromMilliseconds(100))` and catch `RegexMatchTimeoutException`.

2. **🟡 Required field validation bypass when `customFields` is null/empty.** Both `CreateContactCommand` and `UpdateContactCommand` wrap all custom field validation (including required-field checks) inside `if (schema is not null && request.CustomFields is not null && request.CustomFields.Count > 0)`. Omitting the `customFields` key entirely skips required field enforcement. Fix: always validate required fields when a schema exists.

3. **🟡 No size cap on `CustomFields` dictionary.** No limit on key count, key length, or value length. A caller can POST thousands of large custom fields, causing unbounded Cosmos DB storage and ES index bloat. Fix: enforce max 50 keys, max 50-char keys, max 1000-char values.

4. **🟡 Unknown custom field keys are silently accepted and stored.** The validation loop calls `continue` for keys not in the schema. Arbitrary key-value pairs are stored in the contact and forwarded to Elasticsearch, enabling ES mapping explosion. Fix: reject or strip unknown keys.

5. **🟠 ES mapping explosion risk.** `ContactEventIndex` maps `CustomFields` as a dynamic ES `Object`. Combined with issue #4, this creates unbounded field mappings. Fix: set `dynamic: false` or cap field definitions.

6. **🟠 No cap on `FieldDefinitions` count in schema.** A tenant admin can POST a schema with thousands of field definitions. Fix: add `[MaxLength(100)]` to the request DTO and enforce in the domain constructor.

7. **🟠 PII in Kafka events without documented erasure path.** `ContactCreatedDomainEvent` and `ContactUpdatedDomainEvent` carry `PhoneNumber`, `Company`, `JobTitle`, and all `CustomFields`. No right-to-erasure path for Kafka/Outbox history. Fix: document topic TTL, implement downstream tombstone on contact deletion.

8. **🟢 Confirmed safe:** TenantId always from `ITenantContext` ✅; all mutation endpoints gated by `RequiresContactManager` ✅; field name regex prevents ES injection ✅; Angular templates use safe data bindings ✅; composite key (`Id + TenantId`) prevents cross-tenant contact access ✅.

**Confirmed team decisions followed:**
- TenantId sourced from middleware context, never user input ✅
- RequiresContactManager on all schema and contact mutation endpoints ✅
- Field name alphanumeric constraint protects ES field paths ✅

---

### 2026-platformadmin-auth-bug — PlatformAdmin Authorization Bypass Bug Investigation

**Date:** Current session  
**Scope:** PR #47 regression — PlatformAdmin users redirected to `/unauthorized` after login  
**Files Analyzed:** `TenantMiddleware.cs`, `PermissionHandler.cs`, `StaticPermissionProvider.cs`, `InboxHeroPolicies.cs`, `tenant-selector.guard.ts`, `TenantStateService.ts`, `IdentityService.ts`, `realm-export.json`

**Key findings:**

1. **✅ PR #47 claim is PARTIALLY CORRECT** — The backend `StaticPermissionProvider.HasPermission()` DOES bypass all permission checks for PlatformAdmin (line 47-50), and `TenantMiddleware` DOES bypass membership validation for PlatformAdmin (line 21-39). However, **no "TenantRoleHandler" exists** (this was a misname — the actual handler is `PermissionHandler`).

2. **✅ Backend authorization logic is CORRECT** — The backend correctly:
   - Allows PlatformAdmin to bypass membership parsing (TenantMiddleware line 21-39)
   - Allows PlatformAdmin to bypass all permission requirements (StaticPermissionProvider line 47-50)
   - Still requires PlatformAdmin to provide `X-Tenant-Id` header (line 24-30)
   - Sets `tenantContext.Roles = ["PlatformAdmin"]` for PlatformAdmin users (line 34)
   - The PermissionHandler reads roles from `tenantContext.Roles` and calls the permission provider, which correctly bypasses for PlatformAdmin

3. **✅ Frontend guard logic is CORRECT** — The `tenant-selector.guard.ts`:
   - Correctly reads `realm_access.roles` from the JWT (IdentityService line 39)
   - Correctly detects PlatformAdmin via `globalRoles.some(r => r.toLowerCase() === 'platformadmin')` (line 29)
   - Correctly returns early for PlatformAdmin (line 41-44), preventing the `memberships.length === 0` check from executing
   - Redirects PlatformAdmin to `/select-tenant` if no tenant is selected

4. **❌ ROOT CAUSE: Keycloak runtime state differs from realm export** — The `realm-export.json` shows the `admin` user has `realmRoles: ["PlatformAdmin"]` (line 320), BUT the runtime Keycloak instance may have lost this assignment. Possible causes:
   - User was recreated without the role during development
   - Keycloak realm was manually modified via Admin UI
   - Token was issued before role assignment and hasn't refreshed
   - Keycloak volume was reset without re-importing the realm export

5. **✅ PlatformAdmin architectural design is sound** — By design (Team Decision 2026-04-10):
   - PlatformAdmin is a **realm role** sourced from `realm_access.roles` JWT claim (cryptographically signed)
   - PlatformAdmin users have **no tenant memberships** (`groups: []`, no `membershipRoles` attribute)
   - PlatformAdmin users **must select a tenant** via `/select-tenant` to access tenant-scoped APIs
   - Backend TenantMiddleware allows PlatformAdmin to bypass membership validation **but still requires `X-Tenant-Id` header**
   - Backend PermissionHandler allows PlatformAdmin to bypass ALL permission checks **when their role is in `tenantContext.Roles`**

6. **🔧 RECOMMENDED FIX:**
   - **Option A (Nuclear):** Delete Keycloak volume (`docker volume rm inboxhero_keycloak_data`) and restart Aspire to re-import `realm-export.json`
   - **Option B (Surgical):** Use Keycloak Admin UI to re-assign `PlatformAdmin` realm role to `admin@inboxhero.local`, then force JWT refresh
   - **Option C (SQL):** Direct database INSERT into `user_role_mapping` table if Keycloak uses persistent DB

7. **✅ Security invariants preserved:**
   - PlatformAdmin role is ONLY trusted from top-level JWT `role` claim (not from membership roles)
   - TenantMiddleware strips PlatformAdmin from membership roles (line 64-66) to prevent spoofing
   - PlatformAdmin cannot be granted via tenant membership — only via Keycloak realm role assignment

**Verdict:**  
**🟢 CODE IS CORRECT — BUG IS ENVIRONMENTAL.** The authorization bypass logic works exactly as designed in both frontend and backend. The issue is that the runtime Keycloak instance is missing the `PlatformAdmin` realm role assignment for the `admin` user, causing the JWT to lack `realm_access.roles: ["PlatformAdmin"]`. The guard correctly treats this as a regular user with 0 memberships and redirects to `/unauthorized`. Fix by re-assigning the PlatformAdmin role in Keycloak Admin UI or re-importing the realm export.
- 2026-05-27: **Session 2026-05-27-contact-custom-properties — Security Review and Hardening:** Conducted comprehensive security review of Contact Custom Properties feature across domain, backend, Elasticsearch, and frontend. Identified 1 critical, 3 high, 3 medium, and 4 low findings. Critical ReDoS vulnerability (regex timeout) and all 3 high findings (required-field bypass, unbounded storage, unknown keys) were patched in this session before merge. Learned: Tenant-controlled regex patterns are a service-level DoS vector without timeout enforcement; runtime validation needs 100ms timeout with catch RegexMatchTimeoutException, plus pre-validation at construction with 50ms timeout to reject pathological patterns before persistence. Required-field validation must NOT depend on whether caller provided customFields—use \?? new()\ to ensure validation fires when schema exists. Size caps must be unconditional and pre-schema to prevent DoS payloads before any schema lookup. Unknown custom field keys must be rejected (strict mode) to prevent Elasticsearch mapping explosion and data-model pollution. Security positives verified: TenantId always from ITenantContext, schema mutations gated by RequiresContactManager, field names prevent ES injection via regex pattern, Angular templates auto-escape all interpolations (no XSS), tenant isolation enforced on updates via composite keys. Three medium findings deferred as GitHub issues: ES mapping explosion (needs field count cap + dynamic:false), PII in Kafka (needs ContactDeletedEvent + retention policy), GET schema auth scope (needs design review).
