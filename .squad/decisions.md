# Decisions

> Team decisions that affect the whole squad. Agents read this before starting work.

---

### 2026-04-10: Tenant Context Middleware Always in MapDefaultEndpoints()

**By:** Architecture Agent, Copilot Code-Review

**Decision:** `UseTenantContext()` middleware must be called unconditionally in `MapDefaultEndpoints()`. This applies to ALL HTTP services in InboxHero.

**Rationale:**
- All HTTP services are tenant-scoped by design
- Tenant context resolution is safe and necessary for every request
- Centralizing in `MapDefaultEndpoints()` ensures consistency across services
- Non-auth services (e.g., internal services, infra endpoints) still need tenant context

**Impact:**
- Any service calling `MapDefaultEndpoints()` automatically gets tenant context resolution
- Simplifies per-service code — no need to duplicate middleware setup
- Prevents accidental omission of tenant context

**Session:** 2026-04-10-pr36-auth-primitives-review

---

### 2026-04-10: Authentication/Authorization Middleware is Per-Service Opt-In

**By:** Copilot Code-Review, Backend Engineering Agent

**Decision:** `UseAuthentication()` and `UseAuthorization()` middleware are NOT called in `MapDefaultEndpoints()`. Each service decides independently whether to add auth middleware in its `Program.cs` before calling `MapDefaultEndpoints()`.

**Rationale:**
- Not all services require authentication (e.g., health checks, non-auth endpoints)
- Adding auth unconditionally breaks services that don't need it
- Auth is opt-in; tenant context is always-on
- Allows services to remain independent of auth requirements

**Pattern:**
```csharp
// In service Program.cs
app.UseAuthentication();      // Opt-in, if needed
app.UseAuthorization();       // Opt-in, if needed
app.MapDefaultEndpoints();    // Includes UseTenantContext()
```

**Impact:**
- Services are explicit about auth requirements
- Clearer control flow and middleware ordering
- Tenant context is decoupled from auth concerns

**Session:** 2026-04-10-pr36-auth-primitives-review

---

### 2026-04-10: TenantId Unresolved After Middleware → 403 Forbidden

**By:** George Botezat, Code-Review Agent

**Decision:** If TenantId cannot be resolved after middleware runs, return 403 Forbidden immediately. Do NOT throw an exception or default to an empty/invalid tenant.

**Rationale:**
- Prevents implicit access to `Guid.Empty` tenant (safety by default)
- Explicit rejection is clearer than exception handling
- 403 Forbidden is semantically correct (user may not have access to requested tenant)
- Faster failure than exception propagation

**Code pattern:**
```csharp
// In middleware or handler, after resolution attempt
if (context.TenantId == Guid.Empty) 
{
    httpContext.Response.StatusCode = 403;
    return;
}
```

**Impact:**
- Eliminates silent failures or implicit tenant access
- All unresolvable tenant scenarios are treated uniformly
- Cleaner error handling for clients

**Session:** 2026-04-10-pr36-auth-primitives-review

---

### 2026-04-10: PlatformAdmin Role Only From Top-Level JWT Role Claim

**By:** Code-Review Agent, Backend Engineering Agent

**Decision:** The `PlatformAdmin` role MUST only be trusted from the top-level JWT `role` claim. Do NOT trust `PlatformAdmin` from membership roles or any other claim source.

**Rationale:**
- Membership roles are user-controlled or derived from other services
- JWT role claims are cryptographically signed by the auth service
- Prevents privilege escalation via spoofed membership claims
- PlatformAdmin is a system-wide privilege and must have highest trust level

**Code pattern:**
```csharp
// ✅ Correct: Check top-level role claim
var roles = claimsPrincipal.FindAll(ClaimTypes.Role);
bool isPlatformAdmin = roles.Any(r => r.Value == "PlatformAdmin");

// ❌ Wrong: Don't extract PlatformAdmin from membership roles
var membershipRoles = claimsPrincipal.FindAll("member_roles");
// PlatformAdmin should NOT appear here
```

**Impact:**
- Eliminates privilege escalation vector
- Clearer separation between platform-wide and tenant-scoped roles
- Membership roles remain for tenant-level access control

**Session:** 2026-04-10-pr36-auth-primitives-review

---

### 2026-04-10: TryAddScoped for Idempotent DI Registration (consolidated)

**By:** Backend Engineering Agent, Architecture Agent

**Decision:** `AddTenantContext()` and similar middleware registration methods must use `TryAddScoped` (or `TryAddSingleton`, etc.) instead of direct `AddScoped` to ensure idempotent registration. Safe to call multiple times from different sources.

**Rationale:**
- Services may be registered from both `AddServiceDefaults()` and individual service `Program.cs`
- `TryAddScoped` silently skips if already registered (no duplicate exception)
- Prevents runtime errors and simplifies service composition
- Clear intent: "add this if not already present"

**Code pattern:**
```csharp
public static IServiceCollection AddTenantContext(this IServiceCollection services)
{
    return services.TryAddScoped<ITenantContext, TenantContext>();
}
```

**Clarification (2026-04-16, Architect):** Service `Program.cs` files must NOT call `builder.Services.AddTenantContext()` explicitly. It is already registered by both `AddServiceDefaults()` and `AddInboxHeroAuth()`. The explicit calls are safe but create noise. Callers of `AddInboxHeroAuth()` get tenant context automatically — no extra registration needed.

**Impact:**
- Multiple calls to `AddInboxHeroAuth()` or `AddTenantContext()` are safe
- No need to coordinate DI registration across service layers
- Cleaner composition and less error-prone
- Service Program.cs files stay lean — DI ownership is clear

**Session:** 2026-04-10-pr36-auth-primitives-review, 2026-04-18T18-08-50Z-auth-keycloak-review
### 2026-04-07: Always inject `Keycloak__auth-server-url` from AppHost (DevOps)

**Session:** `2026-04-07T18-10-00Z-pr35-split-and-fixes`  
**Filed by:** DevOps  
**Context:** PR #37 Keycloak wiring runtime fix (commit `ca553b1`)

**Decision:**  
Every service wired with `.WithReference(keycloak)` must also receive `.WithEnvironment("Keycloak__auth-server-url", keycloak.GetEndpoint("http"))` from the AppHost.

**Why:**  
`AddKeycloakWebApiAuthentication` reads JWT authority from `Keycloak:auth-server-url` (not from `ConnectionStrings:keycloak`). These are two separate config sections read by two separate subsystems:
- `KeycloakAdmin:AuthServerUrl` → `KeycloakAdminTokenHandler` (client credentials)
- `Keycloak:auth-server-url` → JWT Bearer middleware

Without the AppHost environment override, the Bearer validation middleware falls through to the hardcoded `appsettings.json` value (`http://localhost:18080`). This works for dev but is architecturally wrong: if the port changes or the service is deployed in a Docker network, the JWT authority URL becomes stale.

**Applies to:**
- PR #40 (secure-existing-services) — all 6 newly-secured services
- All future services added to the AppHost with `AddInboxHeroAuth()`

---

### 2026-04-07: All new persistent containers must use `WithDataVolume` (DevOps)

**Session:** `2026-04-07T18-10-00Z-pr35-split-and-fixes`  
**Filed by:** DevOps  
**Context:** PR #37 Keycloak wiring (commit `ca553b1`)

**Decision:**  
All new persistent containers added to the Aspire AppHost must mount a named data volume.

**Why:**  
Inconsistency between containers (some with volumes, some without) makes the infrastructure unreliable. Without a volume, a container's embedded database (Keycloak H2, etc.) lives only in the container's writable layer. If the container is removed and recreated, all runtime state is silently lost.

**Current pattern:**
| Resource | Volume |
|----------|--------|
| Cosmos | `inboxHero-cosmosDb` |
| Kafka | `inboxHero-kafka` |
| Elasticsearch | `inboxHero-elasticsearch` |
| Redis | `inboxHero-redis` |
| SQL Server | `inboxHero-sqlserver` |
| PostgreSQL | `inboxHero-postgres` |
| Azurite | `inboxHero-azurite` |
| Keycloak | `inboxHero-keycloak` |

**Template:**
```csharp
var resource = builder.Add...()
    .WithDataVolume("inboxHero-{resourceName}")
    .WithLifetime(ContainerLifetime.Persistent);
```

---

### 2026-04-07: No `bearerOnly` in realm exports targeting Keycloak 21+ (DevOps)

**Session:** `2026-04-07T18-10-00Z-pr35-split-and-fixes`  
**Filed by:** DevOps  
**Context:** PR #37 Keycloak realm export (commit `ca553b1`)

**Decision:**  
Remove `"bearerOnly": true` from any Keycloak realm clients targeting Keycloak 21 or later.

**Why:**  
`bearerOnly` was deprecated in Keycloak 18, removed from the Admin UI in v21, and removed from the data model in v24+. The AppHost uses **Keycloak 26.5**. Although Jackson deserialiser has `FAIL_ON_UNKNOWN_PROPERTIES=false` (so import doesn't crash), the field is silently discarded, making intent unclear for future versions.

Use explicit flow flags instead:
- `standardFlowEnabled: false`
- `directAccessGrantsEnabled: false`
- `serviceAccountsEnabled: false`
- `publicClient: false`

---

### 2026-04-07: `APP_INITIALIZER` required for OIDC library initialization (Frontend)

**Session:** `2026-04-07T18-10-00Z-pr35-split-and-fixes`  
**Filed by:** Frontend  
**Context:** PR #41 OIDC integration runtime fix (commit `b3b130a`)

**Decision:**  
`angular-auth-oidc-client` requires `checkAuth()` to be called once at app startup, before any route guard evaluates. Use an `APP_INITIALIZER` provider in `app.config.ts`.

**Why:**  
`checkAuth()` is responsible for:
- Restoring a valid token session from storage (e.g. after page refresh)
- Processing OIDC auth-code callback params (`?code=...&state=...`) in the URL

If `checkAuth()` runs after any auth guard has already evaluated, the guard sees `isAuthenticated$ = false` (initial state) and redirects to login before the library has a chance to restore the session.

**Pattern:**
```typescript
{
  provide: APP_INITIALIZER,
  useFactory: () => {
    const oidc = inject(OidcSecurityService);
    return () => oidc.checkAuth().pipe(take(1));
  },
  multi: true,
},
```

Angular waits for this initializer to complete before activating any route.

---

### 2026-04-07: Environment file substitution must be configured in `angular.json` (Frontend)

**Session:** `2026-04-07T18-10-00Z-pr35-split-and-fixes`  
**Filed by:** Frontend  
**Context:** PR #41 Angular build configuration (commit `b3b130a`)

**Decision:**  
Production builds must use `fileReplacements` in `angular.json` to swap `environment.ts` with `environment.prod.ts`.

**Why:**  
Without `fileReplacements`, `ng build --configuration production` still compiles `environment.ts` (containing dev values like hardcoded dev-tunnel URLs) into the production bundle. The production environment file becomes dead code.

**Pattern:**
```json
{
  "production": {
    "fileReplacements": [
      {
        "replace": "src/environments/environment.ts",
        "with": "src/environments/environment.prod.ts"
      }
    ],
    ...
  }
}
```

---

### 2026-04-16: Cosmos Outbox Container TTL Must Be Preserved

**By:** Architecture Agent

**Decision:** `OutboxMessageEntityCosmosDbTypeConfiguration` MUST retain `builder.HasDefaultTimeToLive(-1)` alongside `builder.Ignore(c => c.TimeToLive)`. Both settings serve different purposes and must coexist.

```csharp
builder.HasDefaultTimeToLive(-1);   // container-level: enables per-document TTL
builder.Ignore(c => c.TimeToLive);  // entity-level: EF Core must not write ttl field
```

**Rationale:**
- `InboxHero.AzureFunctions.OutboxPublisher` sets `ttl=7776000` (90 days) on processed messages via the Cosmos SDK directly
- Cosmos DB only honors per-document `_ttl` when the container has `defaultTimeToLive = -1`
- `HasDefaultTimeToLive(-1)` is applied at `EnsureCreatedAsync()` — affects new/fresh environments only
- Removing it causes silent TTL failure: processed outbox messages accumulate indefinitely in new environments

**Applies to:** `OutboxMessageEntityCosmosDbTypeConfiguration.cs` (shared), all Cosmos-backed services using the shared outbox pattern.

**Session:** 2026-04-18T18-08-50Z-auth-keycloak-review

---

### 2026-04-14T19:51:58Z: User Directive — PR #41 Targets master

**By:** George Botezat (via Copilot)

**Decision:** PR #41 must be set to target the `master` branch.

**Session:** 2026-04-18T18-08-50Z-auth-keycloak-review

---

### 2026-04-14T20:23:59Z: User Directive — Do Not Modify keycloak/realm-export.json

**By:** George Botezat (via Copilot)

**Decision:** Do not change `keycloak/realm-export.json`. It is a dev-only file for a learning project and is not intended for production. Agents must not modify it as part of security hardening or any other work.

**Session:** 2026-04-18T18-08-50Z-auth-keycloak-review

---

### 2026-04-14: Auth Callback Component Must Not Call checkAuth()

**By:** Frontend Engineering Agent

**Decision:** `auth-callback.component.ts` must NOT call `oidc.checkAuth()`. The `APP_INITIALIZER` in `app.config.ts` already calls `checkAuth()` once at application bootstrap, before any route guard evaluates. The callback component must only observe `isAuthenticated$` and navigate.

**Rationale:**
- `checkAuth()` processes OIDC callback parameters and restores token sessions
- Calling it twice (APP_INITIALIZER + callback component) is redundant and risks race conditions
- This follows the `angular-auth-oidc-client` library's recommended pattern

```typescript
// ✅ Correct
ngOnInit(): void {
  this.oidc.isAuthenticated$.subscribe(({ isAuthenticated }) => {
    if (isAuthenticated) { /* navigate */ }
  });
}

// ❌ Wrong — APP_INITIALIZER already did this
ngOnInit(): void {
  this.oidc.checkAuth().subscribe({ ... });
}
```

**Session:** 2026-04-18T18-08-50Z-auth-keycloak-review

---

### 2026-04-18: platformAdminTenantId Must Be Present in environment.prod.ts (consolidated)

**By:** Security Agent, Frontend Engineering Agent

**Decision:** `environment.prod.ts` must define `platformAdminTenantId` with the real production platform tenant UUID. `auth.interceptor.ts` reads this value as the fallback `X-Tenant-Id` for PlatformAdmin users; if absent, production PlatformAdmin API calls will 403.

```typescript
// environment.prod.ts
export const environment = {
  production: true,
  apiUrl: '/api',
  keycloakUrl: 'https://keycloak.inboxhero.com',
  platformAdminTenantId: '<prod-platform-tenant-uuid>',  // required
  unlayerProjectId: 285308
};
```

**Why this matters:** Once `fileReplacements` is active in `angular.json` (standing team decision, 2026-04-07), any missing field in `environment.prod.ts` becomes a production bug. This field controls the platform-admin tenant routing path.

**Session:** 2026-04-18T18-08-50Z-auth-keycloak-review

---

### 2026-04-18: Frontend Auth Code Quality Notes

**By:** Frontend Engineering Agent

**Note 1 — atob Unicode safety:** `getAccessTokenClaims()` in `auth.service.ts` uses `atob()` directly. This fails on non-ASCII JWT payload characters. Safe pattern:
```typescript
const decoded = decodeURIComponent(escape(atob(payload.replace(/-/g, '+').replace(/_/g, '/'))));
```
Low risk for current role-only reads (ASCII), but must be hardened before user-facing claims (display name) are read through this path.

**Note 2 — auth-callback routing pattern exempt from signals rule:** `auth-callback.component.ts` uses `OnInit` + manual subscribe for routing side-effects. This is intentional and correct — navigation side-effects don't fit the signals model. Exempt from the signals-over-subscriptions charter rule.

**Note 3 — AUTH_CONFIG_ID export is correct:** `configId` is set in `authConfig.config` and re-exported as `AUTH_CONFIG_ID`. Both the interceptor and `APP_INITIALIZER` correctly import and use it.

**Session:** 2026-04-18T18-08-50Z-auth-keycloak-review

---

### 2026-04-18: C# Build-Time Style Enforcement Must Match Project Output Settings

**By:** Architect

**Decision:** Keep `dotnet_diagnostic.IDE0005.severity = none` while `Directory.Build.props` sets `GenerateDocumentationFile=false`, and do not enforce a private/internal static-field naming rule until the repository adopts a single static-field convention.

**Rationale:**
- `TreatWarningsAsErrors=true` and `EnforceCodeStyleInBuild=true` make `.editorconfig` a build gate, not just an IDE preference file.
- With XML documentation output disabled, enabling `IDE0005` causes Roslyn build failures before normal code analysis.
- The current source base mixes PascalCase and `_camelCase` for private/internal static fields and does not use a meaningful `s_` convention, so enforcing `s_` would create false architectural pressure instead of a durable team standard.

**Applies to:**
- `.editorconfig`
- `Directory.Build.props`

**Follow-up trigger:** If the team later enables XML documentation file generation or performs a repo-wide static-field naming cleanup, this decision can be revisited and stricter enforcement reintroduced deliberately.

**Session:** 2026-04-18T18-58-02Z-editorconfig-migrations

---

### 2026-04-18: Treat `Migrations` Folders as Generated Code in `.editorconfig`

**By:** Architect

**Decision:** Add a repo-root EditorConfig override section `[**/Migrations/**.cs]` with `generated_code = true`.

**Rationale:**
- EF Core migration files are framework-generated artifacts and should not drive naming/style churn in hand-written code.
- A folder-specific generated-code marker is cleaner than disabling large sets of diagnostics one by one.
- Scoping the override to literal `Migrations` directories preserves normal analyzer enforcement everywhere else.

**Impact:**
- All C# files under any `Migrations` folder are excluded from normal Roslyn style/analyzer enforcement.
- Other C# files keep the existing repo-wide analyzer contract unchanged.
- Future services inherit the same behavior automatically when they add standard EF Core `Migrations` folders.

**Session:** 2026-04-18T18-58-02Z-editorconfig-migrations

---

### 2026-04-18: Private/Internal Static Fields Must Not Use `s_` Prefix Enforcement

**By:** Architect

**Decision:** The repo-root `.editorconfig` must not require an `s_` prefix for private/internal static fields. Instead, keep the private/internal `_camelCase` rule for normal fields and add a more specific private/internal static-field rule with `severity = none` so static members are intentionally left unenforced.

**Rationale:**
- The source tree already mixes PascalCase and `_camelCase` static field names.
- There is no meaningful established `s_` convention to codify.
- With `TreatWarningsAsErrors=true` and `EnforceCodeStyleInBuild=true`, forcing an artificial static prefix would create build churn across unrelated services.

**Impact:**
- Private/internal instance fields still follow `_camelCase`.
- Private/internal static fields are not forced into an unstable naming convention.
- Future static-field enforcement should only happen after the repo is migrated to a single real convention.

**Session:** 2026-04-18T18-58-02Z-editorconfig-migrations

---

### 2026-04-18: Standalone dialog openers must not import `MatDialogModule`

**By:** Frontend

**Decision:** Standalone components that only open dialogs via `MatDialog` must inject the service without listing `MatDialogModule` in their `imports`.

**Rationale:**
- `MatDialog` is already available application-wide; opener components do not need template directives from `MatDialogModule`.
- Importing `MatDialogModule` into a lazy route component can create a component-scoped dialog injector and surface `NG0200: Circular dependency detected for _Location` when `dialog.open(...)` runs.
- The dialog component itself can stay a normal standalone import; the issue is the opener creating an unnecessary dialog-scoped provider graph.

**Pattern:**
```typescript
import { MatDialog } from '@angular/material/dialog';

export class FeatureComponent {
  private readonly dialog = inject(MatDialog);

  openFeatureDialog(): void {
    this.dialog.open(FeatureDialogComponent, {
      width: '780px',
      maxHeight: '90vh'
    });
  }
}
```

**Applies to:**
- `src/Web/InboxHero.Web/src/app/features/templates/editor/unlayer-editor.component.ts`

**Session:** 2026-04-18T20:17:08Z-editor-image-dialog-fix

---

### 2026-04-18: Unlayer image library regression needs a real dialog-open test

**By:** Testing

**Decision:** Keep the regression test for `UnlayerEditorComponent.openImageLibrary()` focused on the runtime failure path: instantiate the standalone component, open the real Material dialog, and verify the image-library GET request plus rendered dialog title. Do not reduce this bug to a spy-only assertion on `MatDialog.open`.

**Rationale:**
- The reported failure was an injector/runtime crash (`NG0200` for `_Location`), not a missing method call.
- A spy on `MatDialog.open` cannot prove the dialog injector graph is healthy.
- Verifying the first `/templates/images` request confirms the dialog component was created far enough to run its constructor-driven load path.

**Session:** 2026-04-18T20:17:08Z-editor-image-dialog-fix

---

### 2026-04-18: Gateway Auth Policy is Per-Route, Not Global

**By:** Architect  
**Date:** 2026-04-18  
**Branch:** chore/editorconfig-rules

**Decision:**  
`app.MapReverseProxy()` must NOT use `.RequireAuthorization()`. Authorization policies are declared per-route in `appsettings.json` via `"AuthorizationPolicy"`.

**Rationale:**
- Global `.RequireAuthorization()` makes it impossible to have anonymous routes (e.g., `/api/images` for email-rendered content).
- Per-route `AuthorizationPolicy` gives explicit, auditable control over each route.
- Every new YARP route **must** include an explicit `"AuthorizationPolicy"` — omitting it leaves the route unprotected.

**Impact:**
- When adding new YARP routes, always include `"AuthorizationPolicy": "Default"` (or `"Anonymous"` with justification).
- The gateway `Program.cs` must never re-add `.RequireAuthorization()` to `MapReverseProxy()`.

---

### 2026-04-18: ApiGateway must use route-level auth for proxied image endpoints

**By:** Backend

**Decision:** Do not apply `RequireAuthorization()` globally to `app.MapReverseProxy()` when the gateway serves both protected APIs and intentionally public asset routes. Instead, configure YARP `AuthorizationPolicy` per route and mark `/api/images/{**catch-all}` as `Anonymous` while protected API routes use `Default`.

**Rationale:**
- `EmailTemplateService` intentionally exposes `GET /images/{tenantId}/{id}` as anonymous so uploaded images can render in the email editor preview and in delivered emails.
- Browser image fetches and Unlayer callbacks do not send the SPA's bearer token headers, so a gateway-wide auth requirement blocks legitimate image loads before they reach the backend.
- Route-level YARP auth preserves protection for `/api/templates/**` and other service APIs without weakening the public-by-design image-serving flow.

**Impact:**
- Public image URLs remain reachable through the gateway without authentication.
- Upload/list/delete image APIs remain authenticated under `/api/templates/images`.
- Future mixed-access proxy routes should follow the same pattern instead of relying on backend endpoint metadata alone.

---

### 2026-04-19: Angular Utils Should Use `.util.ts` Suffix

**By:** Frontend  
**Date:** 2026-04-19  
**Branch:** chore/editorconfig-rules

**Decision:**  
Pure utility functions in Angular should use the `.util.ts` suffix and be co-located with the feature they support. Test files should mirror the pattern: `.util.spec.ts`.

**Rationale:**
- `.util.ts` clearly signals standalone, pure functions (no Angular DI)
- Co-location in feature folders (e.g., `features/templates/`) improves discoverability
- Mirrors backend conventions for utility/helper modules
- Distinguishes from services (which use DI and `.service.ts`) and pipes (which are Angular components)

**Example:**
```
features/templates/
  template-image-url.util.ts
  template-image-url.util.spec.ts
  templates.service.ts
```

**Impact:**
- New utilities should follow this pattern
- Existing utilities can be migrated opportunistically during refactoring
- Test coverage expectations: all public utility functions must have specs

**Session:** chore/editorconfig-rules code review

---

### 2026-04-18: Template image URLs must be normalized as public asset URLs

**By:** Frontend

**Context:**  
The Angular templates editor calls `/templates/images` through `HttpClient`, which correctly picks up Bearer auth and tenant headers from the interceptors. The image records returned by the templates service then carry `url: "/images/{tenantId}/{imageId}"`, and those URLs are later used outside `HttpClient` in `<img>` tags, Unlayer image blocks, and copied clipboard text.

**Decision:**  
Frontend code should treat template image URLs as **public asset URLs**, not as authenticated API calls. Normalize any returned `/images/...`, `/api/images/...`, or stale absolute image origins to the current public API origin before handing them to the editor, dialog thumbnails, or persisted design JSON.

**Why:**
- Browser image loads and email clients do **not** use Angular `HttpClient`, so they never get auth headers from the frontend interceptors.
- Relative `/images/...` paths are ambiguous in the SPA and can resolve against the wrong origin.
- Saved Unlayer designs can retain older origins after host or tunnel changes unless image URLs are rewritten on load.

**Follow-up:**  
The frontend should continue using `/api/templates/images` only for authenticated metadata calls and `/api/images/{tenantId}/{imageId}` for public assets. If a deployed tunnel still returns `401` for the public asset route, that environment is behind the current gateway config and needs the anonymous image-route change deployed.

---

### 2026-01-23: EditorConfig Style Changes Are Security-Safe

**Decider:** Security  
**Context:** Review of `chore/editorconfig-rules` branch for security implications

**Summary:**  
EditorConfig rule changes that enforce code style (braces on single-line statements, primary constructors, static field naming conventions) **do not introduce security risks** as long as they produce zero functional logic changes.

**Decision:**  
When reviewing code style refactor branches:

1. **Acceptable changes** (security-neutral):
   - Adding braces to single-line `if`/`for`/`while` statements
   - Converting constructors to primary constructor syntax
   - UTF-8 BOM marker additions
   - Field/parameter naming changes (e.g., `_field` → primary constructor parameter)
   - Whitespace/indentation normalization

2. **Must verify unchanged** (security-critical):
   - HMAC signature verification logic (`signer.VerifyOpenSignature()`, `signer.VerifyClickSignature()`)
   - `[AllowAnonymous]` attribute placement on endpoints
   - Tenant middleware `ShouldSkip()` bypass logic
   - Auth claims transformation (role extraction from JWT)
   - IP anonymization (hashing before storage)
   - Exception throw/catch clauses in validation guards

3. **EditorConfig diagnostic downgrades require justification:**
   - `CA2201: warning → suggestion` — allowed if team acknowledges risk and prefers flexibility
   - `IDE0005: warning → none` — acceptable if temporary (e.g., waiting for doc generation fix)
   - Any downgrade from `error` → `warning` or lower requires explicit security review

**Verification Method:**  
Use `git diff HEAD -- <file>` and visually inspect changed lines. For security-critical files, verify:
```bash
git show HEAD~1:<file> | Select-String -Pattern "<critical-method>" -Context 3,3
git show HEAD:<file> | Select-String -Pattern "<critical-method>" -Context 3,3
```
If both outputs match (modulo whitespace), the change is safe.

**Outcome:**  
`chore/editorconfig-rules` branch: **✅ APPROVED** — zero functional changes to security-sensitive logic.

---

# Sign Out Action Lives on Settings Page

**Date:** 2026-04-19  
**Status:** Decided  
**Decision Made By:** George Botezat  

## Context

The Sign Out button was initially implemented in the sidebar footer alongside the Settings link. However, this placement didn't fit the sidebar's design intent as a navigation menu.

## Decision

The Sign Out action has been relocated to the Settings page (`/settings`) as a dedicated "Session" section below the account preferences form.

## Implementation

### Removed from Sidebar
- **File:** `src/Web/InboxHero.Web/src/app/shared/components/sidebar/sidebar.component.html`
  - Removed the Sign Out button from the footer nav list
- **File:** `src/Web/InboxHero.Web/src/app/shared/components/sidebar/sidebar.component.ts`
  - Removed `signOut()` method and `AuthService` injection
- **File:** `src/Web/InboxHero.Web/src/app/shared/components/sidebar/sidebar.component.scss`
  - Removed `.sign-out-item` styles

### Added to Settings Page
- **File:** `src/Web/InboxHero.Web/src/app/features/settings/settings.component.html`
  - Added a second `mat-card` with title "Session" containing the Sign Out button
  - Button uses `mat-stroked-button color="warn"` with `logout` icon
- **File:** `src/Web/InboxHero.Web/src/app/features/settings/settings.component.ts`
  - Injected `AuthService` from `../../core/auth/auth.service`
  - Added `signOut()` method that calls `this.authService.logout()`
  - Added `MatIconModule` to imports
- **File:** `src/Web/InboxHero.Web/src/app/features/settings/settings.component.scss`
  - Added styles for `.session-card`, `.section-title`, `.section-description`, and `.session-actions`

## Rationale

- **Design Consistency:** Sidebar is reserved for navigation links only
- **User Expectations:** Account-related actions (including session management) are typically found in Settings
- **Reduced Clutter:** Keeps the sidebar clean and focused on navigation
- **Discoverability:** Users naturally look for sign out in Settings/Account sections

## Consequences

- Users must navigate to Settings to sign out (one additional click vs. sidebar)
- Sidebar is now purely navigational with no action buttons
- Settings page becomes the central hub for all account-related actions

## Future Considerations

If additional account actions are added (e.g., "Delete Account", "Export Data"), they should also be placed on the Settings page, potentially as separate cards or sections.


---

### 2026-04-19: Tenant Aggregate with Proper 1-to-Many TenantMembership Relation

**Date:** 2026-04-19  
**Author:** Backend (George's request)  
**Branch:** feature/platform-admin-tenant-selector  
**Status:** Implemented ✅

#### Context

Previously, each TenantMembership row carried a Name column intended to represent the tenant's display name. This was a denormalisation workaround — when the admin needed to list tenants, it had to GroupBy(TenantId) over TenantMemberships and pick the name from one of the rows. This was fragile (name inconsistency across rows), wasteful (redundant data per member), and made GetAllTenantsQuery more complex than it needed to be.

There was also no canonical record of a tenant's own attributes — the tenant only existed implicitly through its membership rows.

#### Decision

Introduce a proper Tenant entity as first-class aggregate root with:

| Property | Type | Notes |
|----------|------|-------|
| Id | Guid | Matches Keycloak group GUID. Supplied by caller (ValueGeneratedNever). |
| Name | string | Display name, max 200 chars, required. |
| CreatedAt | DateTimeOffset | Set at creation time. |
| Memberships | ICollection<TenantMembership> | Navigation. |

TenantMembership becomes a dependent entity:
- Name property **removed** entirely.
- TenantId becomes a proper FK to Tenant.Id (cascade delete).
- Navigation property Tenant Tenant { get; private set; } added.

Factory methods updated:
- TenantMembership.Create(tenantId, userId, userEmail, roles) — 
ame parameter dropped.
- TenantMembership.CreateWithId(id, tenantId, userId, userEmail, roles) — same.

#### Schema Changes

All prior migrations (3 files across 3 dates) were deleted and replaced with a single InitialCreate migration that creates:

1. Invitations table (unchanged)
2. Tenants table (new)
3. TenantMemberships table — now with FK_TenantMemberships_Tenants_TenantId and no Name column

Creation order is correct: Tenants is created before TenantMemberships to satisfy the FK constraint.

#### Feature Updates

| File | Change |
|------|--------|
| GetAllTenantsQuery.cs | Replaced TenantMemberships.GroupBy(...) with Tenants.Include(Memberships).Select(...) |
| AcceptInvitationCommand.cs | Removed the "inherit name from existing member" lookup; TenantMembership.Create no longer takes a name |
| Program.cs | Dev seeder now seeds Tenant first, then TenantMembership (both idempotent) |

#### Dev Seed

\\\
Tenant:
  Id   = 08fa3a83-ceec-411c-90f8-fff7b98f27af
  Name = "Demo Tenant"

TenantMembership:
  Id        = a0000000-0000-0000-0000-000000000001
  TenantId  = 08fa3a83-ceec-411c-90f8-fff7b98f27af
  UserId    = 22efff06-41c5-4e7a-9351-cfa56595eb51
  UserEmail = owner@inboxhero.local
  Roles     = ["TenantOwner"]
\\\

#### Consequences

- **Positive:** Tenant is now a proper domain citizen. Adding tenant-level attributes (logo, plan, flags) requires only adding columns to Tenants.
- **Positive:** GetAllTenantsQuery is simpler and avoids GroupBy edge cases.
- **Positive:** Data integrity — no more possibility of the same tenant appearing with inconsistent names across membership rows.
- **Breaking:** Existing database must be dropped and recreated (dev only; all migrations reset). Production migration path would need a data migration script.
- **Note:** No JsonSerializerContext file in this service — TenantSummary continues to rely on the shared context / reflection fallback.

---

### 2026-04-19: Platform Admin Tenant Selector UI

**Date:** 2026-04-19  
**By:** Frontend Engineering Agent  
**Status:** Implemented

#### Context

PlatformAdmin users need to select a tenant context before accessing InboxHero's tenant-scoped features. Previously, PlatformAdmins bypassed tenant selection entirely and used a hardcoded fallback tenant ID from environment config. This prevented them from switching between tenants or managing multiple tenant contexts.

#### Decision

Implement a dual-flow tenant selector:
- **Regular users**: select from their JWT-based membership claims (existing flow)
- **PlatformAdmin users**: select from all tenants via GET /tenant-management/admin/tenants API

Components:
- AdminService (core/services/admin.service.ts): calls admin-only endpoints
- TenantSelectorComponent: detects PlatformAdmin role and switches flow
- "Switch Tenant" button in sidebar footer (visible to PlatformAdmin only)

#### Implementation

##### AdminService

\\\	ypescript
@Injectable({ providedIn: 'root' })
export class AdminService {
  getAllTenants(): Observable<TenantSummary[]> {
    return this.http.get<TenantSummary[]>('/tenant-management/admin/tenants');
  }
}
\\\

##### TenantSelectorComponent logic

\\\	ypescript
ngOnInit(): void {
  const isPlatformAdmin = this.authService.hasRole('PlatformAdmin');
  this.isPlatformAdmin.set(isPlatformAdmin);

  if (isPlatformAdmin) {
    this.adminService.getAllTenants().subscribe(tenants => {
      this.adminTenants.set(tenants);
    });
  } else {
    this.memberships.set(this.authService.getMemberships());
  }
}
\\\

##### Sidebar "Switch Tenant" button

\\\html
@if (isPlatformAdmin()) {
  <button mat-list-item class="nav-item switch-tenant-item" (click)="switchTenant()">
    <mat-icon matListItemIcon>swap_horiz</mat-icon>
    <span matListItemTitle>Switch Tenant</span>
  </button>
}
\\\

#### Consequences

- **Positive**: PlatformAdmin can now switch between tenant contexts without re-deploying or changing environment config
- **Positive**: PlatformAdmin sees all tenants in the system with member counts, making it easy to navigate multi-tenant setups
- **Positive**: Removed hardcoded platformAdminTenantId fallback from uth.interceptor.ts, simplifying auth logic
- **Positive**: Sidebar UX is consistent — both Settings and Switch Tenant use mat-list-item with (click) handlers

- **Neutral**: Backend agent already implemented most of the logic changes; frontend agent only added AdminService and sidebar UI

#### Related

- Backend decision: ackend-admin-tenants-endpoint.md
- Frontend history: 2026-04-19 — Platform Admin tenant selector and AdminService

---

### 2026-04-19: Tenant Name Display and Switch Tenant Relocation

**Date:** 2026-04-19  
**Author:** Frontend  
**Feature:** Platform Admin Tenant Workflow

#### Context

The GET /api/tenant-management/admin/tenants endpoint was updated to return a 
ame field alongside 	enantId and memberCount. The old tenant selector only displayed an abbreviated 	enantId as the primary label, which was not user-friendly.

Additionally, the "Switch Tenant" sidebar button was a PlatformAdmin-only action cluttering the sidebar navigation that all users see (conditionally rendered, but still part of the nav model).

#### Decisions

##### 1. 
ame is optional on TenantSummary

Added 
ame?: string (optional) rather than 
ame: string (required) to the TenantSummary interface. This allows the frontend to be deployed before or independently of the backend change — if 
ame is absent, the UI falls back to 	enantId. No breaking change.

##### 2. Display hierarchy: name primary, tenantId secondary

When a 
ame is present, the card <h3> shows the name and a smaller monospace 	enant-id-label span shows the abbreviated 	enantId below it. When no name is present, the <h3> shows the 	enantId directly and no secondary label renders. This matches common admin UI patterns (name as human-readable, ID as technical reference).

##### 3. Switch Tenant moved to Settings page

The "Switch Tenant" action is an occasional admin task, not a frequent navigation action. Moving it to Settings:
- Keeps the sidebar clean for all users
- Groups it with other account/admin actions (Sign Out)
- Follows the principle of "settings/config actions belong in settings"

The Settings page renders a "Platform Administration" card section only when isPlatformAdmin() is true, using the same pattern as other role-gated UI in the app.

##### 4. Sidebar simplified

With Switch Tenant removed, the sidebar no longer needs Router, AuthService, or computed imports. These were removed to keep the component lean.

#### Files Changed

- core/services/admin.service.ts — TenantSummary.name?: string added
- eatures/auth/tenant-selector/tenant-selector.component.html — name/id display hierarchy
- eatures/auth/tenant-selector/tenant-selector.component.scss — .tenant-id-label styles
- shared/components/sidebar/sidebar.component.ts — removed Router, AuthService, computed, switchTenant()
- shared/components/sidebar/sidebar.component.html — removed Switch Tenant button
- eatures/settings/settings.component.ts — added isPlatformAdmin, Router, switchTenant()
- eatures/settings/settings.component.html — added Platform Administration card


---

# Domain Audit Findings — Not All Services Need Domain Layers

**By:** Domain Modeling Agent  
**Date:** 2026-04-19  
**Context:** Comprehensive domain modeling audit across all InboxHero microservices

## Decision

Not all microservices require a domain layer. CQRS read-side projection services and pure orchestration services may intentionally lack domain models. Services should not have "Domain" folders containing only DTOs, read models, or projection documents — these are infrastructure concerns.

## Rationale

During the domain audit, three distinct service patterns emerged:

1. **Domain-rich services** (ContactManagementApi, TenantManagementService, EmailTemplateService, CampaignService) — These have complex business rules, invariants, state transitions, and aggregate boundaries. They correctly use domain entities, value objects, and domain events.

2. **CQRS read-side services** (EngagementProjectionService, potentially AnalyticsService) — These consume Kafka events and project them into query-optimized stores (Elasticsearch, PostgreSQL materialized views). They have no business logic, only data transformation. Their "domain" folders contain projection documents or read models, not true domain entities.

3. **Pure orchestration services** (EmailSendingService) — These coordinate infrastructure components (Akka.NET actors, SMTP, Redis) without complex business logic. Actor messages are commands/DTOs, not domain entities.

Services in categories 2 and 3 do not benefit from domain modeling. Forcing a domain layer where none exists leads to:
- Anemic domain models (public setters, no behavior)
- Misnamed folders (calling projection documents "domain entities")
- Confusion about DDD boundaries
- Over-engineering

## Pattern

### For CQRS read-side services:
- Folder structure: `Infrastructure/Projections/` or `Infrastructure/ReadModels/`
- No domain layer required
- Projection documents are immutable records or DTOs
- No domain events (they consume events, don't produce domain events)

### For orchestration services:
- Folder structure: `Infrastructure/Actors/` (for Akka.NET), `Application/Commands/`, etc.
- No domain layer required unless business complexity emerges
- Messages/commands are DTOs, not domain entities

### For domain-rich services:
- Folder structure: `Domain/` with aggregates, entities, value objects, domain events
- Follow DDD tactical patterns strictly
- Use ContactManagementApi as reference implementation

## Impact

- **EngagementProjectionService**: Rename `Domain/` to `Projections/` or move to `Infrastructure/Elasticsearch/Documents/`
- **AnalyticsService**: Determine if read models or domain entities. If read models, move to `Infrastructure/ReadModels/`
- **EmailSendingService**: Document that no domain layer exists by design (orchestration-only service)
- **Architecture docs**: Clarify which services have/need domain layers and why

## Future Work

- Document this pattern in architecture decision records (ADRs)
- Create service classification matrix (domain-rich vs. read-side vs. orchestration)
- Establish guidelines for when to introduce a domain layer in initially domain-free services (e.g., if EmailSendingService gains retry logic/delivery tracking, create an `EmailMessage` aggregate)

## References

- `.squad/agents/domain/domain-audit-plan.md` — full audit findings
- ContactManagementApi — reference domain model implementation
- EngagementProjectionService — example of misnamed "Domain" folder (should be Projections)
- EmailSendingService — example of intentionally domain-free orchestration service

---

### 2026-04-19: Domain audit implementation complete

**By:** Domain (via George)

**What:** Implemented all Priority 1 and Priority 2 domain audit fixes and all value object recommendations across all 8 InboxHero microservices on the `squad/domain-analysis` branch.

#### Value Objects Created

1. **EmailAddress** (`Shared.Kernel/ValueObjects/EmailAddress.cs`)
   - Moved from ContactManagementApi to Shared.Kernel for cross-service reuse
   - Validates email format using `System.Net.Mail.MailAddress`
   - Normalizes to lowercase
   - Extends `ValueObject` abstract class for equality semantics

2. **FromEmailAddress** (`Shared.Kernel/ValueObjects/FromEmailAddress.cs`)
   - Composite value object encapsulating sender name + email
   - Properties: `string Name`, `EmailAddress Email`
   - Validates name is non-empty and max 200 chars
   - Extends `ValueObject` for proper equality

3. **HttpUrl** (`Shared.Kernel/ValueObjects/HttpUrl.cs`)
   - `readonly record struct` for lightweight immutability
   - Validates HTTP/HTTPS scheme only
   - Uses `Uri.TryCreate` for parsing validation

#### Domain Entity Updates

- **CampaignService.Campaign**: Added computed `From` property returning `FromEmailAddress` (keeps underlying `FromName` and `FromEmail` properties for backward compatibility with EF Core mappings)
- **AnalyticsService.CampaignLink**: Changed `OriginalUrl` from `string` to `HttpUrl` (eliminates manual validation)
- **TenantManagementService.TenantMembership**: Changed `UserEmail` from `string` to `EmailAddress`
- **TenantManagementService.Invitation**: Changed `InviteeEmail` from `string` to `EmailAddress`

#### Priority 1 Fixes (Structural)

1. **SegmentationService**: Added `IAggregateRoot` marker to `Segment` aggregate
2. **EngagementProjectionService**: Renamed `Domain/` to `Projections/` (files are Elasticsearch index documents, not domain entities)
3. **EmailTemplateService**: Moved `ITemplateStorageService`, `IImageStorageService`, `ImageInfo`, `ImageStreamResult` from `Domain/` to `Infrastructure/Storage/` (infrastructure interfaces don't belong in domain layer)
4. **AnalyticsService**: Moved `AnalyticsEvent`, `CampaignSnapshot`, `CampaignRecipient` from `Domain/` to `Infrastructure/ReadModels/` (anemic POCOs with public setters and no behavior — confirmed as read models, not domain entities)

#### Priority 2 Fixes (Domain Events & Encapsulation)

1. **TenantManagementService — Domain Events**:
   - Created `InvitationAcceptedDomainEvent` (raised in `Invitation.Accept()`)
   - Created `InvitationRevokedDomainEvent` (raised in `Invitation.Revoke()`)
   - Made `Invitation` extend `Entity` and implement `IAggregateRoot` (was a POCO with manual Id/TenantId properties, now inherits from base classes and can raise domain events)

2. **CampaignService — Domain Events & Cache Keys**:
   - Created `CampaignStatsUpdatedDomainEvent` (raised in `SetStats()`)
   - `SetStats()` now updates `LastModifiedAt` (was missing)
   - Moved cache key construction from `Campaign` domain entity to `Infrastructure/Cache/CampaignCacheKeys` static class
   - Updated `Campaign.Start()` to use `CampaignCacheKeys` helper instead of removed instance properties
   - Updated `CampaignStartingDomainEventHandler` to use `CampaignCacheKeys` (no longer accesses Campaign properties)

3. **SegmentationService — Immutability & Validation**:
   - Changed `Criteria.SubCriteria` from `List<Criteria>?` to `IReadOnlyList<Criteria>?` for immutability (Criteria is a tree structure; must be immutable by design)
   - Moved `ValidCriteriaAttribute` from `Domain/` to `Features/Validation/` (validation attribute used on endpoint DTOs, not a domain concern)

#### Architectural Decisions

- **Value object storage strategy**: For now, kept underlying primitive properties on aggregates (e.g., Campaign still has `FromName` and `FromEmail` as separate properties) and exposed value objects via computed properties. This minimizes breaking changes to EF Core entity configurations and handlers. Backend agent can optionally refactor to use value objects directly with EF Core conversions later.
- **Cache key construction**: Moved from domain entity properties to a static infrastructure helper class (`CampaignCacheKeys`). Domain events still carry cache keys as strings (part of the event contract), but the keys are now constructed by the domain method (`Start()`) using the infrastructure helper, not stored as instance properties.
- **Invitation as aggregate root**: Made `Invitation` a proper aggregate root (extends `Entity`, implements `IAggregateRoot`) so it can raise domain events. This aligns with the pattern used by `Tenant` and other aggregates in the codebase.

#### EF Core Changes Needed (Data Agent's Job)

1. **Shared.Kernel — Value Object Conversions**:
   - No EF Core config needed for `EmailAddress` (uses `ValueObjectJsonConverterFactory` for JSON serialization)
   - `HttpUrl` is a `readonly record struct` — EF Core will need a value converter if stored directly

2. **CampaignService**:
   - `Campaign.FromName` and `FromEmail` remain as-is (backward compatible)
   - Computed `From` property is not mapped (EF Core ignores computed properties by default)

3. **AnalyticsService**:
   - `CampaignLink.OriginalUrl` changed from `string` to `HttpUrl` — needs `.HasConversion()` to store as string

4. **TenantManagementService**:
   - `TenantMembership.UserEmail` changed to `EmailAddress` — needs `.HasConversion()` OR `.OwnsOne()` depending on storage preference
   - `Invitation.InviteeEmail` changed to `EmailAddress` — needs `.HasConversion()` OR `.OwnsOne()`
   - `Invitation` now extends `Entity` — needs `Ignore(x => x.TenantId)` (self-referential, like Tenant) and `Ignore(x => x.DomainEvents)` (or use `.HasField("_domainEvents").UsePropertyAccessMode(PropertyAccessMode.Field)` if Events table exists)

#### Handler Changes Needed (Backend Agent's Job)

1. **TenantManagementService.CreateInvitationCommand**: Already fixed to wrap `InviteeEmail` string as `EmailAddress` in the handler (line 46: `InviteeEmail = new EmailAddress(request.InviteeEmail)`)
2. **TenantManagementService**: Other handlers that access `TenantMembership.UserEmail` or `Invitation.InviteeEmail` will need to call `.Value` to unwrap the EmailAddress VO
3. **CampaignService**: Handlers that reference `campaign.CacheContactsKey`, `campaign.CacheMetadataKey`, etc. have already been updated to use `CampaignCacheKeys` static methods
4. **AnalyticsService**: Handlers that create or use `CampaignLink.OriginalUrl` will need to wrap/unwrap `HttpUrl` VO

#### Testing Impact

- All changes build successfully with `TreatWarningsAsErrors=true`
- Unit tests may need updates where EmailAddress, HttpUrl, or FromEmailAddress are now used (constructors now validate format)
- Integration tests should verify EF Core conversions work correctly once Data agent implements them

#### Git Commits

All work completed on `squad/domain-analysis` branch with 5 commits:
1. `feat: add EmailAddress, FromEmailAddress, HttpUrl value objects to Shared.Kernel`
2. `feat: update domain entities to use shared value objects`
3. `fix: resolve priority 1 DDD violations`
4. `feat: add missing domain events, fix Criteria immutability, move cache keys to infrastructure`
5. `fix: resolve compilation errors after domain changes`

**Ready for:** Data agent to implement EF Core value object conversions, Backend agent to update remaining handlers if needed.

---

# Decision: Shared Value Objects in InboxHero.Shared.Kernel

**Date:** 2026-04-19  
**Status:** Proposed  
**Decider:** Domain (Domain Modeling Agent)  
**Context:** Value Object Opportunity Analysis

## Context

During a comprehensive domain audit and value object analysis across all InboxHero services, we identified that the `EmailAddress` value object (currently in `InboxHero.ContactManagementApi`) is needed in multiple services:
- **ContactManagementApi:** `Contact.Email`
- **TenantManagementService:** `Invitation.InviteeEmail`, `TenantMembership.UserEmail`
- **CampaignService:** Potentially `Campaign.FromEmail` (currently validated via `[EmailAddress]` attribute)

Additionally, the concept of a "sender email address" (`FromEmail` + `FromName`) appears consistently across:
- **CampaignService:** `Campaign.FromEmail` and `Campaign.FromName`
- **AnalyticsService:** `CampaignSnapshot.FromEmail` and `CampaignSnapshot.FromName` (read model)
- **EmailSendingService:** `SendEmail.FromEmail` and `SendEmail.FromName` (actor message)

## Decision

We propose the following shared value objects in `InboxHero.Shared.Kernel/ValueObjects/`:

### 1. Move `EmailAddress` to Shared.Kernel (Tier 1 — High Priority)

**Current location:** `InboxHero.ContactManagementApi/Domain/ContactAggregate/EmailAddress.cs`  
**Target location:** `InboxHero.Shared.Kernel/ValueObjects/EmailAddress.cs`

**Rationale:**
- Email validation is a cross-cutting domain concern
- Eliminates duplicated `[EmailAddress]` attribute validation at endpoint level
- Centralizes RFC email format validation and normalization logic
- Already well-implemented as a `ValueObject` subclass — just needs to be moved

**Services affected:**
- ContactManagementApi (update namespace reference)
- TenantManagementService (use for InviteeEmail, UserEmail)
- Potentially CampaignService (use for FromEmail)

**Implementation:** Already exists — move file, update namespace to `InboxHero.Shared.Kernel.ValueObjects`, register in `SharedContractsJsonContext` for JSON serialization.

---

### 2. Create `FromEmailAddress` Composite Value Object (Tier 1 — High Priority)

**Location:** `InboxHero.Shared.Kernel/ValueObjects/FromEmailAddress.cs`

**Rationale:**
- `FromEmail` and `FromName` are always used together as a pair in campaign/email sending contexts
- Encapsulating them together ensures consistency and prevents partial updates
- Centralizes "sender" validation logic (email format + name presence)

**Design decision:** Two options proposed:

**Option A (Simple):** Reuse `EmailAddress` for `FromEmail` field only, keep `FromName` as string
```csharp
public EmailAddress FromEmail { get; private set; }
public string FromName { get; private set; }
```

**Option B (Composite — RECOMMENDED):** Combine into a single value object
```csharp
public sealed class FromEmailAddress : ValueObject
{
    public string Name { get; }
    public EmailAddress Email { get; }
    
    public FromEmailAddress(string name, string email)
    {
        Name = !string.IsNullOrWhiteSpace(name) ? name.Trim() 
            : throw new ArgumentException("Sender name cannot be empty.", nameof(name));
        Email = new EmailAddress(email);
    }
    
    protected override IEnumerable<object> GetEqualityComponents()
    {
        yield return Name;
        yield return Email;
    }
}

// Usage:
public FromEmailAddress FromAddress { get; private set; }
```

**Recommended:** **Option B (composite)** — FromEmail and FromName are semantically a single concept (the email sender). Treating them as a composite value object enforces consistency and makes the domain model more expressive.

**Services affected:**
- CampaignService (refactor `Campaign` to use `FromEmailAddress` instead of two string properties)
- AnalyticsService (read model — may keep as strings or project from VO)
- EmailSendingService (actor messages — may keep as strings or use VO for consistency)

---

### 3. Create `HttpUrl` Value Object (Tier 2 — Nice to Have)

**Location:** `InboxHero.Shared.Kernel/ValueObjects/HttpUrl.cs`

**Rationale:**
- `CampaignLink.OriginalUrl` is currently validated only via `.Trim()` and non-empty check
- URL validation (format, scheme) would prevent invalid URLs from being stored
- Could be useful for other services in the future (image URLs, webhook URLs, etc.)

**Implementation:** Use `readonly record struct` for performance (no heap allocation)

```csharp
public readonly record struct HttpUrl
{
    public string Value { get; }
    
    public HttpUrl(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("URL cannot be null or empty.", nameof(value));
        
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
            throw new ArgumentException("Invalid URL format.", nameof(value));
        
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException("URL must use HTTP or HTTPS scheme.", nameof(value));
        
        Value = value.Trim();
    }
    
    public override string ToString() => Value;
}
```

**Services affected:**
- AnalyticsService (`CampaignLink.OriginalUrl`)

**Priority:** Medium — improves validation but not critical.

---

## Consequences

### Positive
- ✅ Centralizes email validation logic across all services
- ✅ Eliminates duplicated `[EmailAddress]` attribute validation at endpoints
- ✅ Enforces domain invariants at construction time (invalid state is impossible)
- ✅ Makes domain model more expressive (`FromEmailAddress` is clearer than two separate strings)
- ✅ Shared value objects in Shared.Kernel follow established DDD patterns in the codebase

### Negative
- ⚠️ Requires refactoring `Campaign` aggregate to use composite VO (breaking change to entity structure)
- ⚠️ EF Core configuration needs `OwnsOne` for composite value objects (more complex mapping)
- ⚠️ JSON serialization needs explicit registration in `SharedContractsJsonContext`
- ⚠️ Read models (AnalyticsService) may need projection logic to flatten `FromEmailAddress` back to two columns

### Neutral
- 🔹 Value objects add one level of indirection (constructor call instead of direct string assignment)
- 🔹 Shared.Kernel grows in scope (acceptable — this is exactly what Shared.Kernel is for)

---

## Alternatives Considered

### Alternative 1: Keep validation attributes at endpoints
**Rejected because:**
- Validation attributes are application-layer concerns, not domain
- Domain entities can be constructed in invalid states if attributes are bypassed
- Validation logic is scattered across endpoints instead of centralized

### Alternative 2: Create `NonEmptyString` value object for all string properties
**Rejected because:**
- Over-engineering — most strings (Name, Subject, Description) have no format rules beyond non-empty
- Simple guard clauses (`ArgumentException.ThrowIfNullOrWhiteSpace`) are sufficient and more readable
- Would add ceremony without clear benefit

### Alternative 3: Use `readonly record struct` for `EmailAddress`
**Rejected because:**
- `EmailAddress` already extends `ValueObject` base class (works well)
- Switching to struct would require manually implementing equality for multi-property VOs
- Structs can't inherit from classes (would lose `ValueObject` abstraction)
- Performance gain is negligible for email addresses (not hot path)

---

## Implementation Checklist

If this decision is accepted:

- [ ] Move `EmailAddress.cs` from ContactManagementApi to `Shared.Kernel/ValueObjects/`
- [ ] Update namespace to `InboxHero.Shared.Kernel.ValueObjects`
- [ ] Register in `SharedContractsJsonContext` for JSON serialization
- [ ] Update ContactManagementApi to reference shared VO (namespace change)
- [ ] Update TenantManagementService to use `EmailAddress` for InviteeEmail, UserEmail
- [ ] Create `FromEmailAddress` composite VO in Shared.Kernel (if Option B chosen)
- [ ] Refactor `Campaign` to use `FromEmailAddress` instead of `FromEmail + FromName` strings
- [ ] Update CampaignService EF Core configuration to use `OwnsOne` for `FromEmailAddress`
- [ ] Update CampaignService handlers and endpoints to work with composite VO
- [ ] Update AnalyticsService `CampaignSnapshot` projection (decide if read model keeps strings or uses VO)
- [ ] (Optional) Create `HttpUrl` value object and refactor `CampaignLink.OriginalUrl`

---

## Open Questions for Architecture Team

1. **FromEmailAddress design:** Do we prefer Option A (simple reuse of EmailAddress) or Option B (composite value object)? Recommend Option B for semantic clarity.

2. **Read model handling:** Should AnalyticsService `CampaignSnapshot` (PostgreSQL read model) use the `FromEmailAddress` VO, or keep two string columns and project from the VO? Recommend keeping strings in read models for query simplicity.

3. **Actor message DTOs:** Should EmailSendingService actor messages (`SendEmail`) use the `FromEmailAddress` VO for consistency, or keep DTOs as simple strings? Recommend keeping DTOs simple unless actors need to enforce domain validation.

4. **HttpUrl priority:** Should we implement `HttpUrl` now (Tier 2) or defer until we have more URL validation needs across services? Recommend defer — low priority.

---

**Next steps:** Await Architecture team decision. If approved, Domain agent will implement Phase 1 (move EmailAddress) and Phase 2 (create FromEmailAddress) as separate PRs.

---

# Decision: TenantMembership must be added through Tenant.AddMembership()

**Date:** 2026-04-19  
**Author:** Backend (Copilot)  
**Context:** PR #45 — Architect review raised that direct `db.TenantMemberships.Add()` bypasses the aggregate boundary.

## Decision

`TenantMembership` must always be added through `Tenant.AddMembership(userId, email, roles)`, never by calling `db.TenantMemberships.Add()` directly.

## Rationale

- `Tenant` is the aggregate root. Memberships are part of its consistency boundary.
- Direct DbSet writes bypass invariant enforcement and domain event emission.
- EF Core is configured to populate `Tenant._memberships` via the backing field — the collection is only exposed as `IReadOnlyList<TenantMembership>`.

## Pattern

```csharp
var tenant = await db.Tenants
    .Include(t => t.Memberships)
    .FirstOrDefaultAsync(t => t.Id == tenantId, ct)
    ?? throw new NotFoundException(...);

tenant.AddMembership(userId, email, roles);
await db.SaveChangesAsync(ct);
```

## Affected Files

- `Domain/Tenant.cs` — `AddMembership()` method + `_memberships` backing field
- `Infrastructure/DbContexts/TenantManagementDbContext.cs` — `.HasField("_memberships").UsePropertyAccessMode(PropertyAccessMode.Field)`
- `Features/Invitations/AcceptInvitation/AcceptInvitationCommand.cs` — updated to load tenant first

---

### 2026-04-19 22:48: Handler updates for domain value objects

**By:** Backend

**What:** Updated handlers after Domain implemented EmailAddress/HttpUrl/FromEmailAddress value objects

**Changes:**
- `TenantManagementService/Features/Tenants/GetMembers/GetMembersQuery.cs` — Added `.Value` to `m.UserEmail` in EF Core projection for `TenantMemberResponse`
- `TenantManagementService/Features/Invitations/AcceptInvitation/AcceptInvitationCommand.cs` — Added `.Value` to `invitation.InviteeEmail` when building Keycloak user query URL
- `AnalyticsService/Features/Links/TrackClick/TrackClickEndpoint.cs` — Added `.Value` to `link.OriginalUrl` in two places: response DTO (`AnalyticsEventIngested.Url`) and redirect return statement

**Patterns established:**
- Use `.Value` to unwrap `EmailAddress`/`HttpUrl` value objects in handlers when:
  - Building EF Core projections (`.Select(m => new Response(m.Field.Value))`)
  - Passing to URI escaping/building (`Uri.EscapeDataString(email.Value)`)
  - Returning from redirect endpoints (`TypedResults.Redirect(url.Value)`)
  - Constructing response DTOs with string properties
- Both value objects have implicit string conversions, but EF Core projections and explicit string operations require `.Value`
- JSON serialization is handled by `ValueObjectJsonConverterFactory` — no manual context registration needed

---

### 2026-04-20 08:28: EF Core value converter configs for domain VOs

**By:** Data  
**What:** Added `HasConversion()` configurations for `EmailAddress` and `HttpUrl` value objects introduced by Domain  
**Migrations created:**
- `TenantManagementService`: `20260419204907_DomainValueObjects` (no schema changes)
- `AnalyticsService`: `20260420062746_DomainValueObjects` (no schema changes)

**Schema changes:** None. Value converters store VOs as strings with the same column name and type as before. The conversions are transparent to the database schema.

**Pattern:** `HasConversion(v => v.Value, v => new VO(v))` for single-property value objects

**Constructor Binding Fix:**  
`CampaignLink` had a constructor expecting `string originalUrl` but property was `HttpUrl OriginalUrl`. EF Core couldn't bind the constructor parameter. Fixed by adding a private parameterless constructor to `CampaignLink` for EF materialization (standard pattern for entities with constructors).

**Entity Type Configuration Styles:**
- `TenantManagementService`: Inline configuration in `DbContext.OnModelCreating()`
- `AnalyticsService`: Separate `IEntityTypeConfiguration<T>` files per entity
- Both patterns work; AnalyticsService pattern is more modular for complex configurations

