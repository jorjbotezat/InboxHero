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

---

### 2026-04-23: UpdateMemberRoles Vertical Slice

**By:** Backend Engineering Agent

**Decision:** Implemented a new vertical slice `Features/Tenants/UpdateMemberRoles/` in `TenantManagementService` to allow tenant owners to update the roles assigned to a tenant member.

**Endpoint:**
```
PUT /tenants/{tenantId:guid}/members/{userId}/roles
Authorization: RequiresTenantOwner
Body: { "roles": ["CampaignManager", "TemplateDesigner"] }
Response: 204 No Content
```

**Design Notes:**
1. **Roles live only in the local DB** — Fine-grained tenant roles (`CampaignManager`, `TemplateDesigner`, `ContactManager`, `Analyst`, `TenantOwner`) are stored exclusively in `TenantMembership.Roles` (SQL Server). No Keycloak realm-role assignment is performed.
2. **Validation via `BadRequestException`** — GlobalUsings imports both `System.ComponentModel.DataAnnotations` and `InboxHero.Shared.Exceptions`, making `ValidationException` ambiguous. `BadRequestException` is unambiguous and semantically correct, mapping to HTTP 400.
3. **Allowed roles validated against `InboxHeroRoles` constants** — Handler maintains a `HashSet<string> AllowedRoles` populated from `InboxHeroRoles` constants, ensuring role validation is always consistent.
4. **Tenant context guard** — Endpoint validates `tenantId` (route param) against `tenantContext.TenantId` before dispatching, consistent with `GetMembersEndpoint` and `RemoveMemberEndpoint`.

**Files Created:**
- `Features/Tenants/UpdateMemberRoles/UpdateMemberRolesCommand.cs` — `UpdateMemberRolesRequest` DTO + `UpdateMemberRolesCommand` IRequest + `UpdateMemberRolesHandler`
- `Features/Tenants/UpdateMemberRoles/UpdateMemberRolesEndpoint.cs` — `IEndpoint` mapping

**Build Status:** 0 errors, 0 warnings

**Session:** 2026-04-23T17-52-55Z-user-management-roles

---

### 2026-04-23: Frontend Role Management UI

**By:** Frontend Engineering Agent

**Decision:** Extended the Team page to support role management for both `TenantOwner` and `PlatformAdmin` users, adding in-place role editing via `EditRolesDialogComponent`.

**Key Decisions:**

---

### 2026-04-25: Invitation Flow Security Hardening — Two-Phase Acceptance with Keycloak Atomicity

**Date:** 2026-04-25  
**By:** Backend Engineering Agent  
**Status:** Implemented

#### Context

The invitation acceptance flow had several security and reliability issues:
1. Hosted password-setup return path was broken: after Keycloak returned with `complete=true`, the invitation was not reliably accepted
2. Backend acceptance was bearer-token-only for existing users; the Keycloak sign-in step was not enforced server-side
3. Acceptance was not atomic with Keycloak membership claim update; invitation could be consumed while Keycloak user attributes failed to update
4. Local URL wiring used `https://localhost:4200` instead of `http://localhost:4200`

#### Decision

Implemented a two-phase invitation acceptance flow:

**Phase 1: Keycloak Authentication Completion**
- New endpoint: `POST /invitations/complete-keycloak-auth` (authenticated)
- Called by frontend after Keycloak redirect with `complete=true`
- Verifies the authenticated user matches the invitation recipient
- Verifies password setup is complete
- Marks invitation with `KeycloakCompletedAt` timestamp

**Phase 2: Invitation Acceptance**
- Existing endpoint: `POST /invitations/accept` (anonymous)
- Now requires `KeycloakCompletedAt` to be set before acceptance
- Performs Keycloak operations (group membership, attributes) first
- Only marks invitation as accepted (`ConsumedAt`) after all Keycloak operations succeed
- Makes acceptance atomic with Keycloak updates

#### Domain Changes
- Added `Invitation.KeycloakCompletedAt` nullable DateTime field
- Added `Invitation.MarkKeycloakCompleted()` method
- Updated `Invitation.Accept()` to require KeycloakCompleted before acceptance
- Migration: `AddKeycloakCompletedAtToInvitations`

#### Configuration Fix
- Updated `appsettings.json`: `FrontendBaseUrl` changed from `https://localhost:4200` to `http://localhost:4200`

#### Impact
- **Enforces Keycloak authentication**: Both new and existing users must complete Keycloak flow server-side
- **Atomic acceptance**: Invitation is only consumed after Keycloak operations succeed
- **Clear state tracking**: `KeycloakCompletedAt` provides audit trail of authentication step
- **Secure**: User identity is verified via JWT claims, not just bearer token possession

**Session:** 2026-04-25T18-31-20Z-review-fixes

---

### 2026-04-25: Invitation Flow Hosted Password Setup Return Handling

**By:** Frontend Engineering Agent  
**Date:** 2026-04-25  
**Status:** Implemented

#### Decision

The hosted password setup flow for new user invitations must:
1. Pass an explicit `returnUrl` with `?complete=true` to the backend's `start-hosted-password-setup` endpoint
2. When returning from hosted setup with `?complete=true`, immediately accept the invitation (user is not authenticated yet)
3. Clear the in-memory token immediately after calling `acceptInvitation()` to minimize exposure
4. Only store `pendingInvitationToken` in sessionStorage for the existing-user sign-in flow

#### Rationale

**Problem:**  
The previous flow assumed users would be authenticated after password setup, but Keycloak's hosted password setup only creates the user account — it doesn't log them in. This caused the `?complete=true` return path to fail because it waited for authentication that never happened.

**Solution:**  
For `requiresPasswordSetup` invitations returning with `?complete=true`, we now:
- Call `acceptInvitation()` immediately without checking authentication state
- The backend validates the token and completes the invitation
- Show success message with "Sign in to access your workspace" prompt
- User then signs in normally with their new password

For existing user invitations (no password setup needed):
- The flow remains unchanged: store token in sessionStorage, redirect to Keycloak login, return authenticated, then accept

#### Token Exposure Reduction
- Token is held in component memory (`private token = ''`) during the active flow
- Token is cleared immediately before the `acceptInvitation()` call completes
- `pendingInvitationToken` in sessionStorage is only used for existing-user sign-in flow
- Password setup flow keeps token only in the URL and component memory

#### Impact
- Password setup flow now reliably completes
- Token exposure window is minimized
- Both invitation paths (new user + existing user) work correctly
- No changes needed to backend (backend already supports `returnUrl` parameter)

**Code Changes:**
- `accept-invitation.component.ts`: Split `tryCompleteAfterHostedFlow()` to handle both paths correctly, clear token before API call
- `accept-invitation.service.ts`: Added `returnUrl` parameter to `startHostedPasswordSetup()`

**Session:** 2026-04-25T18-31-20Z-review-fixes

---

### 2026-04-25: API Gateway Anonymous Invitation Routes — YARP Route Precedence

**Date:** 2026-04-25  
**By:** DevOps Agent  
**Status:** Implemented

#### Decision

Added a dedicated YARP route for anonymous invitation endpoints at `/api/tenant-management/invitations/**` that bypasses authentication. This route is positioned **before** the general tenant-management route to ensure proper matching precedence.

#### Context

TenantManagementService has three anonymous invitation endpoints:
- `GET /invitations/preview` — preview invitation details
- `POST /invitations/accept` — accept invitation
- `POST /invitations/start-hosted-password-setup` — trigger Keycloak password setup

The API Gateway had only one route for all tenant-management traffic with `AuthorizationPolicy: Default`, blocking these anonymous endpoints.

#### Implementation

**File:** `src/Services/InboxHero.ApiGateway/appsettings.json`

```json
"tenant-management-invitations-route": {
  "ClusterId": "tenant-management-cluster",
  "Match": {
    "Path": "/api/tenant-management/invitations/{**catch-all}"
  },
  "AuthorizationPolicy": "Anonymous",
  "Transforms": [
    {
      "PathPattern": "/api/invitations/{**catch-all}"
    }
  ]
},
"tenant-management-route": {
  "ClusterId": "tenant-management-cluster",
  "Match": {
    "Path": "/api/tenant-management/{**catch-all}"
  },
  "AuthorizationPolicy": "Default",
  "Transforms": [
    {
      "PathPattern": "/api/{**catch-all}"
    }
  ]
}
```

#### Rationale
- **Route order matters in YARP**: More specific routes must come first. The `/invitations/**` route is positioned before the general `/{**catch-all}` route.
- **Least privilege**: Only invitation endpoints are anonymous; all other tenant-management routes remain protected.
- **Consistency with service layer**: The endpoints are already marked `[AllowAnonymous]` in TenantManagementService; this aligns the gateway behavior.

#### Impact
- Anonymous users can now access invitation flow endpoints via the API Gateway
- All other tenant-management endpoints remain protected by default auth policy
- No changes needed to service-level code

**Session:** 2026-04-25T18-31-20Z-review-fixes

---

### 2026-04-25: Local Development HTTP Scheme Consistency

**Date:** 2026-04-25  
**By:** DevOps Agent  
**Status:** Verified

#### Decision

Local development environment uses **`http://localhost:4200`** (not `https`) for the Angular frontend across all config.

#### Context

During code review, discovered inconsistency where TenantManagementService `appsettings.json` had `FrontendBaseUrl: "https://localhost:4200"`, but:
- Keycloak realm config (`keycloak/realm-export.json`) uses `http://localhost:4200/*` for redirect URIs
- AppHost serves Angular on `http://localhost:4200` (port 4200 mapped to internal 4201)
- Angular dev server itself runs on HTTP in local mode

This caused redirect mismatches and broken invitation email links.

#### Implementation

**File:** `src/Services/InboxHero.TenantManagementService/appsettings.json`

Already corrected to:
```json
"TenantManagement": {
  "BaseUrl": "https://localhost:5115",
  "FrontendBaseUrl": "http://localhost:4200"
}
```

#### Rationale
- **Environment parity**: Local dev should match the actual Aspire/Keycloak/Angular setup.
- **No TLS needed locally for SPA**: The Angular dev server runs HTTP; services use HTTPS (5xxx ports), but the frontend is HTTP (4200).
- **Keycloak alignment**: The realm export already defines HTTP-only redirect URIs for local client.

#### Production Notes
In production:
- `FrontendBaseUrl` should point to the actual HTTPS frontend URL (e.g., `https://app.inboxhero.com`)
- Keycloak redirect URIs will be updated to production URLs
- This is a **local-only** convention

#### Impact
- Invitation emails and redirects generated by TenantManagementService now correctly link to `http://localhost:4200`
- Keycloak OAuth flows work without redirect URI mismatches
- No code changes required elsewhere

**Session:** 2026-04-25T18-31-20Z-review-fixes

---

### 2026-04-25: Invitation Acceptance Transaction Ordering — Defer Consumption Until Keycloak Success

**Date:** 2026-04-25  
**By:** Security Agent  
**Status:** Recommended

#### Context

The `AcceptInvitationHandler` performs multiple mutations across Keycloak (enable user, add to group, update attributes) and SQL Server (mark invitation consumed, upsert membership). Currently, `invitation.Accept()` is called early in the flow, which sets `ConsumedAt` in memory before any Keycloak mutations occur.

If a Keycloak mutation fails after `invitation.Accept()` is called, the invitation state is inconsistent until `SaveChangesAsync()` either commits or rolls back. More critically, if the final Keycloak attribute update fails after `SaveChangesAsync()` commits, the invitation is marked consumed but the user's membership claims are stale.

#### Decision

**Defer `invitation.Accept()` until immediately before `SaveChangesAsync()`.**

Move the `invitation.Accept()` call from its current early position to after all Keycloak mutations succeed. This ensures the invitation is marked consumed only if:
1. The user has a permanent password (verified upfront)
2. The Keycloak user is enabled
3. The Keycloak group exists and the user is added to it
4. The `TenantMembership` is created/updated in SQL

The final Keycloak attribute update (membership roles) can still fail after the invitation is consumed, but this is a lower-severity issue (user must refresh session) compared to allowing the invitation to be consumed before core prerequisites succeed.

#### Rationale
- **Reduces partial state windows:** Invitation consumption is the "point of no return." It should only happen after all prerequisites are confirmed.
- **Self-documenting:** Reading the code top-to-bottom, the `invitation.Accept()` call near the `SaveChangesAsync()` clearly signals the commit boundary.
- **Does not eliminate all failure modes:** The final attribute update can still fail, but this is a session-refresh issue, not a data corruption issue.

#### Impact
- **File affected:** `src/Services/InboxHero.TenantManagementService/Features/Invitations/AcceptInvitation/AcceptInvitationCommand.cs`
- **Change:** Move `invitation.Accept()` to between Keycloak group add and tenant membership upsert (after all core operations, before SaveChangesAsync).
- **Risk:** Low — this is a pure ordering change with no functional impact on success paths.

#### Follow-up
If the team wants stronger transactional guarantees, consider a saga pattern with compensating actions (e.g., remove user from Keycloak group if membership creation fails). This is beyond the scope of the current recommendation but should be considered for future resilience improvements.

**Session:** 2026-04-25T18-31-20Z-review-fixes

---


1. **`canManageTeam` replaces `isTenantOwner`** — Signal returns `true` for both `TenantOwner` and `PlatformAdmin` roles. PlatformAdmin users select a tenant at login and carry `X-Tenant-Id` for their entire session, giving them the same access flow.
2. **`TeamService.updateMemberRoles` endpoint** — Calls `PUT /tenant-management/tenants/{tenantId}/members/{userId}/roles` with full role array replacement (not a patch).
3. **`EditRolesDialogComponent`** — Standalone component, signals-based, receives `TeamMember` via `MAT_DIALOG_DATA`. Role options managed as `signal<RoleOption[]>` with `computed()` for selected subset. Closes with `true` on success (triggering `loadMembers()` refresh), `false` on cancel.
4. **Error notification hygiene** — Component-level `notifications.error()` calls not used in error callbacks. Global `errorInterceptor` already shows error toast for every failed HTTP request; duplicate toasts would result.

**Files Created:**
- `features/team/edit-roles/edit-roles-dialog.component.ts` — dialog logic with role option management
- `features/team/edit-roles/edit-roles-dialog.component.html` — template with Material Form and role checkboxes
- `features/team/edit-roles/edit-roles-dialog.component.scss` — minimal styling

**Files Modified:**
- `team.service.ts` — added `updateMemberRoles()`
- `team-list.component.ts` — renamed `isTenantOwner` → `canManageTeam`, added `openEditRolesDialog()`
- `team-list.component.html` — updated guard conditions, added Edit Roles button

**Build Status:** Angular build exit code 0

**Session:** 2026-04-23T17-52-55Z-user-management-roles
If both outputs match (modulo whitespace), the change is safe.

**Outcome:**  
`chore/editorconfig-rules` branch: **✅ APPROVED** — zero functional changes to security-sensitive logic.

---

---

### 2026-05-27: Contact Custom Properties — Domain Design (consolidated)

**By:** Domain Modeling Agent  
**Date:** 2026-05-27  
**Status:** Implemented  
**Session:** 2026-05-27-contact-custom-properties

**Decision:** Implemented ContactSchema aggregate and extended Contact with profile and custom fields.

**Key Decisions:**
1. **ContactSchema** — Separate aggregate root (not child of Contact), one per tenant, defines tenant-scoped field definitions
2. **Contact extensions** — PhoneNumber, Company, JobTitle as nullable private-set strings; CustomFields as Dictionary<string, string?>
3. **FieldDefinition** — readonly record struct with case-insensitive name uniqueness, name pattern validation (`^[a-zA-Z][a-zA-Z0-9_]*$`), max 50 chars
4. **Schema validation** — Delegated to command handlers (not domain); handlers validate CustomFields against schema before persisting
5. **Domain events** — ContactSchemaCreatedDomainEvent and ContactSchemaUpdatedDomainEvent defined in Backend Events/ folder

**Invariants Enforced:**
- Contact.TenantId not empty
- Contact.Email not null
- ContactSchema.TenantId not empty
- Field names unique (case-insensitive)
- Field name pattern + length validation

**Files Created:**
- `Domain/ContactSchemaAggregate/ContactSchema.cs`
- `Domain/ContactSchemaAggregate/FieldDefinition.cs`
- `Domain/ContactSchemaAggregate/FieldType.cs`
- `Domain/ContactAggregate/Contact.cs` (extended)

---

### 2026-05-27: Contact Custom Properties — Backend Implementation (consolidated)

**By:** Backend Engineering Agent  
**Date:** 2026-05-27  
**Status:** Implemented  
**Session:** 2026-05-27-contact-custom-properties

**Decision:** Full backend implementation of ContactSchema feature with validation pipeline and security hardening.

**Key Decisions:**
1. **FieldDefinitions storage** — `HasConversion` to JSON string (not OwnsMany, due to record struct); schema queries load entire document
2. **Separate Cosmos container** — ContactSchemas in own container (low-volume config vs high-volume contact data)
3. **Validation in handlers** — Custom field validation runs in CreateContactCommand/UpdateContactCommand after schema load
4. **PUT schema is upsert** — Simplifies client integration; POST returns 409 Conflict if schema exists
5. **Size caps enforced** — Max 50 custom fields, 50-char keys, 1000-char values (security hardening)
6. **Unknown keys rejected** — All unknown custom field keys rejected with descriptive error (security hardening)
7. **FieldDefinitions capped at 100** — [MaxLength(100)] on schema request DTOs (security hardening)
8. **Validation order** — (1) Size cap unconditional, (2) Schema validation when schema exists: reject unknown keys, check required fields, validate values

**Validation Pipeline Order (Canonical Pattern):**
1. Size cap check (if request.CustomFields not null) — fast-fail
2. Schema validation (if schema not null) — runs always when schema exists:
   - Reject unknown keys
   - Check all required fields (even if caller omitted customFields)
   - Validate provided values per field definition
3. Single aggregated ValidationException response

**Files Modified/Created:** 22 files including 3 endpoints (Create, Update, Get), domain event handlers, DB config, JSON context.

---

### 2026-05-27: Contact Custom Properties — Elasticsearch Indexing (consolidated)

**By:** Elasticsearch Agent  
**Date:** 2026-05-27  
**Status:** Implemented  
**Session:** 2026-05-27-contact-custom-properties

**Decision:** Extended ContactSearchDocument and index mappings with custom field support.

**Key Decisions:**
1. **Profile fields** — PhoneNumber, Company, JobTitle use text + keyword mapping (consistent with Email/FirstName/LastName pattern)
2. **CustomFields as ES object** — Object<Dictionary<string, string?>> exposes each key as dot-notation queryable field
3. **Dynamic mapping enabled** — CustomFields use dynamic:true for flexible tenant-defined fields
4. **Backward compatibility** — All new fields use init with defaults; existing consumers unaffected

**Mapping Strategy:**
- Profile fields queryable via both full-text and exact-match (keyword) 
- CustomFields directly queryable by SegmentationService via dot notation (e.g., customFields.loyaltyPoints)
- No query engine changes required in SegmentationService

**Files Modified:**
- `Shared/InboxHero.Shared.Contracts/Contacts/ContactSearchDocument.cs`
- `Services/InboxHero.ContactManagementApi/Infrastructure/Elasticsearch/ContactEventIndex.cs`

---

### 2026-05-27: Contact Custom Properties — Frontend Implementation (consolidated)

**By:** Frontend Engineering Agent  
**Date:** 2026-05-27  
**Status:** Implemented  
**Session:** 2026-05-27-contact-custom-properties

**Decision:** Implemented Contact Schema UI across form, settings, and segment builder.

**Key Decisions:**
1. **Schema service** — getSchema() returns null on 404 (catchError pattern avoids error interceptor toast)
2. **Contact form** — Static fields (phone, company, jobTitle) + dynamic custom fields loaded from schema
3. **Settings page** — New ContactSchemaComponent with inline add-field form (no dialog layer)
4. **Segment builder** — fieldOptions as signal, custom fields appended with `customFields.{name}` prefix matching ES paths
5. **No unnecessary imports** — Removed CommonModule from SettingsComponent

**UI Components Created:**
- ContactSchemaComponent — schema settings with inline field editor
- Updated contact-form-dialog to support dynamic custom fields
- Updated segment-form-dialog to expose custom field options

**Decision Notes:**
- Inline add-field form keeps UX lightweight
- catchError pattern prevents confusing error toasts for expected 404 (no schema yet)
- customFields.{name} prefix ensures segment builder queries match Elasticsearch nested paths

**Files Modified/Created:** 10 files (models, service, form, settings, segment builder)

---

### 2026-05-27: Contact Custom Properties — Testing (consolidated)

**By:** Testing Agent  
**Date:** 2026-05-27  
**Status:** Implemented  
**Session:** 2026-05-27-contact-custom-properties

**Decision:** Comprehensive unit test suite for Contact Schema feature.

**Test Coverage (51 Passing Tests):**
- ContactSchemaAggregate: domain invariants, field validation, uniqueness enforcement
- FieldDefinition: regex validation with timeouts, pre-validation, construction rules
- Schema CRUD: create, update, get handlers + error cases
- Contact CRUD: custom field validation, required fields, size caps, unknown-key rejection
- Edge cases: empty customFields, no schema defined, tenant isolation, case-insensitive matching

**Test Project:** `tests/Services/InboxHero.ContactManagementApi.Tests/`  
**Framework:** xUnit + FluentAssertions + NSubstitute  
**Status:** All 51 tests passing, no compilation errors

---

### 2026-05-27: Contact Custom Properties — Security Review (consolidated)

**By:** Security Agent  
**Date:** 2026-05-27  
**Status:** Identified  
**Session:** 2026-05-27-contact-custom-properties

**Findings Summary:**
- 🔴 **Critical (1):** ReDoS in regex validation (no timeout) — PATCHED ✅
- 🟡 **High (3):** Required field bypass, unbounded storage, unknown keys stored — PATCHED ✅
- 🟠 **Medium (3):** ES mapping explosion, FieldDefinitions count, PII in Kafka — IDENTIFIED FOR FOLLOW-UP
- 🟢 **Low (4):** Auth scope, MaxLength mismatches, phone validation, regex UI

**Security Positives:**
- ✅ TenantId always from ITenantContext (never user-provided)
- ✅ Schema mutations gated by RequiresContactManager
- ✅ Field name regex prevents ES injection
- ✅ No XSS in Angular templates (auto-escaping)
- ✅ Tenant isolation enforced on updates

---

### 2026-05-27: Contact Custom Properties — ReDoS Protection (consolidated)

**By:** Domain Modeling Agent  
**Date:** 2026-05-27  
**Status:** Patched  
**Session:** 2026-05-27-contact-custom-properties

**Decision:** All tenant-controlled regex patterns MUST use timeout + pre-validation.

**Fixes Applied:**
1. **Validate() method** — 100ms timeout on Regex.IsMatch(), catches RegexMatchTimeoutException → validation failure (not 500)
2. **Constructor pre-validation** — Test regex at construction with 50ms timeout, rejects pathological patterns before persistence

**Canonical Rule:** For any tenant-controlled regex pattern:
- Runtime validation: TimeSpan.FromMilliseconds(100)
- Construction pre-validation: TimeSpan.FromMilliseconds(50)
- Always catch RegexMatchTimeoutException + ArgumentException

**Files Modified:**
- `Domain/ContactSchemaAggregate/FieldDefinition.cs`
- `GlobalUsings.cs` (added System.Text.RegularExpressions)

---

### 2026-05-27: Contact Custom Properties — Validation & Size Cap Hardening (consolidated)

**By:** Backend Engineering Agent  
**Date:** 2026-05-27  
**Status:** Patched  
**Session:** 2026-05-27-contact-custom-properties

**Decision:** Patch high-severity validation gaps and enforce size limits.

**Fixes Applied:**

1. **Required-field validation always fires** — Separated size-cap guard from schema-validation block; validation runs whenever schema exists (even if caller omits customFields)

2. **Size caps on CustomFields** — Unconditional pre-schema guard:
   - Max 50 keys per dictionary
   - Max 50 characters per key
   - Max 1000 characters per value

3. **Unknown keys rejected** — Compute unknownKeys and reject with descriptive error; all schema violations surfaced in single response

4. **FieldDefinitions capped at 100** — [MaxLength(100)] on both create/update schema request DTOs, enforced at ASP.NET Core model-validation layer

**Files Modified:**
- `Features/Contacts/Create/CreateContactCommand.cs`
- `Features/Contacts/Update/UpdateContactCommand.cs`
- `Features/Contacts/Schema/CreateContactSchemaEndpoint.cs`
- `Features/Contacts/Schema/UpdateContactSchemaEndpoint.cs`

---

### 2026-05-27: Medium Security Findings — Deferred to Issues (consolidated)

**By:** Security Agent  
**Date:** 2026-05-27  
**Status:** Identified for follow-up  
**Session:** 2026-05-27-contact-custom-properties

**Medium Findings (Not Fixed in This Session):**

1. **ES mapping explosion via dynamic CustomFields**
   - Issue: Without cap on FieldDefinitions, CustomFields object can create unbounded ES mappings
   - Recommendation: Set dynamic:false on CustomFields object OR use fixed-size keyword array; cap total_fields.limit

2. **PII in Kafka without erasure path**
   - Issue: ContactCreatedDomainEvent/ContactUpdatedDomainEvent carry PhoneNumber, Company, JobTitle, CustomFields (potential PII); GDPR right-to-erasure doesn't purge Kafka topic
   - Recommendation: Implement ContactDeletedEvent in downstream consumers; set Kafka topic retention <= 90 days

3. **GET /contacts/schema auth scope**
   - Issue: Currently RequiresContactManager; if future roles (data-entry, viewer) need to render forms, they get 403
   - Recommendation: Verify whether schema read should be broader tenant access or manager-only

**These issues will be filed as GitHub issues for tracking.**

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

---

### 2026-05-27: Contact Custom Properties — Architecture Review Conditions (consolidated)

**By:** Architecture Agent  
**Date:** 2026-05-27  
**Status:** APPROVED WITH CONDITIONS  
**Session:** 2026-05-27-architecture-review-and-fixes

**Review Verdict:** Contact Custom Properties feature implementation is **APPROVED** pending fixes for C1 and C3 (high-severity convention violations). C2, C4, C5 are design/scale decisions tracked separately.

---

## Condition 1 (C1): ContactSchemaCreated/Updated Domain Event Handlers Must Be Activated or Removed

**Status:** ✅ FIXED — Handlers deleted (Option B selected)

**Finding:**
`ContactSchemaCreatedDomainEventHandler` and `ContactSchemaUpdatedDomainEventHandler` are dead code. The `OutboxEventTypeResolver` in `ContactManagementApi/Program.cs` does not register `ContactSchemaCreatedDomainEvent` or `ContactSchemaUpdatedDomainEvent`. The `KafkaEventsHandler` consumer loop skips unregistered event types with a debug log. The handlers are therefore unreachable at runtime, despite being registered with MediatR.

**Options:**
- **Option A — Activate the handlers:** Register events in OutboxEventTypeResolver and give handlers real work (cache invalidation, read model updates). Correct path if schema changes need in-process reactions.
- **Option B — Remove the handlers:** If no in-process reaction needed, delete handlers. Domain events still written to Outbox and published to Kafka for future external consumers. Handlers only logging today.

**Decision:** Option B — Removed dead log-only handlers. If schema cache or read model introduced later, add real handlers at that time.

**Implementation:**
- Deleted `src/Services/ContactManagementApi/Features/Schemas/Created/ContactSchemaCreatedDomainEventHandler.cs`
- Deleted `src/Services/ContactManagementApi/Features/Schemas/Updated/ContactSchemaUpdatedDomainEventHandler.cs`

---

## Condition 2 (C2): ContactSchema Domain Events Topic Strategy

**Status:** 🟡 Pending team decision (tracked as architecture consideration)

**Finding:**
`ContactSchemaCreatedDomainEvent` and `ContactSchemaUpdatedDomainEvent` are written to the Outbox (default "Contacts" Cosmos container). The `PublishContactsEvents` Azure Function monitors "Contacts" and publishes all outbox messages to `contact-events`. Schema events ride the `contact-events` topic, which was designed for Contact lifecycle events (Created, Updated, Deleted). Downstream consumers skip schema events gracefully via type resolver, but topic carries mixed semantics.

**Options:**
- **Option A — Accept `contact-events` co-mingling (Recommended):** Schema events are low-frequency. Type resolver framework handles unknown types gracefully. No operational impact today. Mark as known trade-off in architecture docs.
- **Option B — Dedicated `contact-schema-events` topic:** Add `TopicNames.ContactSchemaEvents`. Add new Azure Function `PublishContactSchemaEvents` monitoring "ContactSchemas" container. Requires OutboxMessage routing to per-context container.

**Decision:** Option A for now. Option B when there is a confirmed downstream consumer of schema events.

**Tracking:** GitHub issue filed for future optimization.

---

## Condition 3 (C3): Add `ResourceNames.CosmosContainer.ContactSchemas` Constant

**Status:** ✅ FIXED — Constant added, references updated

**Finding:**
The Cosmos DB container name `"ContactSchemas"` is hardcoded in `ContactSchemaEntityTypeConfiguration.cs`. Convention requires all Cosmos container names as shared constants in `ResourceNames.CosmosContainer` (precedents: `ResourceNames.CosmosContainer.Contacts`, `ResourceNames.CosmosContainer.Segments`).

**Required Change:**
```csharp
// ResourceNames.cs
public static class CosmosContainer
{
    public const string Contacts = "Contacts";
    public const string Segments = "Segments";
    public const string ContactSchemas = "ContactSchemas"; // ADD THIS
}

// ContactSchemaEntityTypeConfiguration.cs
builder.ToContainer(ResourceNames.CosmosContainer.ContactSchemas); // use constant
```

**Implementation:**
- Added `ContactSchemas = "ContactSchemas"` to `ResourceNames.CosmosContainer` in `src/Shared/InboxHero.Shared/ResourceNames.cs`
- Updated `ContactSchemaEntityTypeConfiguration.cs` to reference constant instead of hardcoded string
- Build: 0 errors, 0 warnings
- Tests: 51 passed

---

## Condition 4 (C4): Schema Validation in Command Handlers — Caching Caveat for Scale

**Status:** 🟡 Accepted pattern, pre-scale optimization noted

**Finding:**
`CreateContactCommand` and `UpdateContactCommand` perform a cross-aggregate read (`ContactSchemas`) within a Contact mutation command. This is consistent with InboxHero's existing pragmatic CQRS approach and is architecturally acceptable (read-only, same service, no cross-service boundary).

**Caveat for Scale:**
Every contact create/update now adds one Cosmos DB read for tenant's schema. Acceptable at low contact volume. Before bulk import features are added, introduce Redis read-through cache for `ContactSchema` (keyed by `tenantId`, TTL of a few minutes) to eliminate per-request Cosmos roundtrips.

**Action:** Document caveat in code; GitHub issue filed for future optimization before bulk import.

**Applies to:** `CreateContactCommand.cs`, `UpdateContactCommand.cs`, and any future bulk import handlers.

---

## Condition 5 (C5): Orphan Field Cleanup — Pre-Scale Review Item

**Status:** 🟡 Pre-scale review consideration

**Finding:**
When a `ContactSchema` removes a field definition, existing Contacts may retain values for that field in `CustomFields`. No cleanup mechanism exists. Low risk today; before scaling, review deletion cascade strategy (whether to cascade-delete custom field values, archive them, or audit them).

**Action:** Document consideration in architecture notes; monitor in scale planning; GitHub issue filed for pre-scale review.

---

## Summary

✅ **Conditions C1 & C3 (High Severity):** FIXED and verified  
🟡 **Conditions C2, C4, C5 (Design/Scale):** Decisions made, tracked as GitHub issues  

Feature is now **APPROVED FOR PRODUCTION MERGE**.


- core/services/admin.service.ts — TenantSummary.name?: string added
- eatures/auth/tenant-selector/tenant-selector.component.html — name/id display hierarchy
- eatures/auth/tenant-selector/tenant-selector.component.scss — .tenant-id-label styles
- shared/components/sidebar/sidebar.component.ts — removed Router, AuthService, computed, switchTenant()
- shared/components/sidebar/sidebar.component.html — removed Switch Tenant button
- eatures/settings/settings.component.ts — added isPlatformAdmin, Router, switchTenant()
- eatures/settings/settings.component.html — added Platform Administration card


---

### 2026-06-02: Automation Journeys — Domain Aggregate Model

**By:** Domain Modeling Agent
**Date:** 2026-06-02
**Status:** Designed
**Session:** 2026-06-02-automation-journeys

**Decision:** Model **AutomationJourney** and **JourneyInstance** as separate aggregate roots with clear invariant boundaries.

- **AutomationJourney** is an aggregate root responsible for:
  - Journey identity and tenant ownership
  - Trigger definition (SegmentCriteria + SegmentId)
  - Ordered action definition (contiguous StepOrder starting at 1)
  - Lifecycle transitions (Draft/Paused → Active, Active → Paused)

- **JourneyInstance** is a separate aggregate root created only through AutomationJourney.CreateJourneyInstance(...) overloads that accept ContactCreatedIntegrationEvent or ContactUpdatedIntegrationEvent.

- On instance creation, raise JourneyEmailTriggeredEvent from the domain so dispatch intent is explicit and outbox-compatible.

**Rationale:** This keeps invariant enforcement inside the domain model while preserving service boundaries. AutomationJourney governs definition/lifecycle invariants, while JourneyInstance captures per-contact execution intent and event semantics. The design remains persistence-agnostic and avoids application/infrastructure leakage into domain behavior.

---

### 2026-06-02: Automation Journeys — Data Persistence Strategy

**By:** Data Engineering Agent
**Date:** 2026-06-02
**Status:** Designed
**Session:** 2026-06-02-automation-journeys

**Decision:** Persist AutomationJourney and JourneyInstance in CampaignDbContext with specific EF Core configuration.

**Schema:**
- Composite PK: (Id, TenantId) on both tables
- Unique constraint on JourneyInstances (JourneyId, ContactId) for idempotency/race safety
- AutomationJourney.Actions persisted as JSON in 
varchar(max) with a ValueComparer for change tracking
- TriggerDefinition persisted as flattened columns (TriggerType, TriggerSegmentId) using EF Core ComplexProperty

**Rationale:**
- JourneyAction is a eadonly record struct, so OwnsMany cannot be used directly as a dependent entity type
- JSON persistence keeps aggregate shape intact without introducing extra mutable persistence entities
- Flattened trigger columns preserve queryability for segment-triggered journeys while keeping the domain value object

**Impact:**
- New migration 20260601173923_AddAutomationJourneyPersistence creates AutomationJourneys and JourneyInstances tables
- JourneyInstances now has DB-level duplicate prevention for concurrent contact events

---

### 2026-06-02: Automation Journeys — Outbox Topic Routing

**By:** Backend Engineering Agent
**Date:** 2026-06-02
**Status:** Designed
**Session:** 2026-06-02-automation-journeys

**Decision:** Route journey-triggered emails via typed outbox topic resolver.

**Context:** CampaignService now publishes both campaign lifecycle events and journey-triggered email events through the SQL outbox. We need JourneyEmailTriggeredEvent to go to journey-events while keeping existing campaign events on campaigns-events.

**Implementation:** Extended SqlOutboxProcessor<TContext> with an optional Func<OutboxMessage, string> topic resolver. CampaignService wires it so:
- JourneyEmailTriggeredEvent → journey-events
- all other outbox messages → campaigns-events

**Rationale:** Using one processor and one outbox table preserves existing outbox atomicity and avoids race/duplication risks introduced by multiple processors competing for the same rows.

**Impact:**
- Backward compatible: existing services keep single-topic behavior without changes
- CampaignService can safely publish disjoint event types to different topics

---

### 2026-06-02: Automation Journeys — AppHost Topic Wiring

**By:** DevOps Engineering Agent
**Date:** 2026-06-02
**Status:** Designed
**Session:** 2026-06-02-automation-journeys

**Decision:** CampaignService must explicitly declare Kafka topic dependencies in AppHost for automation journey flow.

**Topic Dependencies:**
- contact-events (trigger source dependency)
- journey-events
- journey-events-dlq

**Rationale:** Even when consumer handlers are still rolling out, explicit AppHost wiring keeps topology transparent and prevents hidden runtime coupling. A dedicated journey-events channel separates single-contact automation actions from bulk campaign lifecycle traffic on campaigns-events, reducing accidental cross-flow processing.

**Files:**
- src/Aspire/InboxHero.AppHost/Program.cs
- docs/eventcatalog/channels/contact-events.mdx
- docs/eventcatalog/channels/journey-events.mdx

---

### 2026-06-02: Automation Journeys — Integration Testing Strategy

**By:** Testing Agent
**Date:** 2026-06-02
**Status:** Designed
**Session:** 2026-06-02-automation-journeys

**Decision:** Use shared in-memory SQLite for automation journey integration tests.

**Approach:**
- Use shared in-memory SQLite in tests for ContactJourneyTriggerEventHandler so unique indexes and DbUpdateException behavior are exercised realistically
- Keep assertions focused on one persisted JourneyInstance under concurrent handling
- Remove explicit HasColumnType("nvarchar(max)") from AutomationJourney.Actions; SQL Server still maps strings as 
varchar(max) by default, while SQLite can create schema without syntax errors

**Impact:**
- Tests now validate both dedupe constraint enforcement and idempotency path
- CampaignService model remains functionally equivalent for SQL Server runtime

---

### 2026-06-02: Automation Journeys — Elasticsearch Contact Evaluation Query

**By:** Search Engineering Agent
**Date:** 2026-06-02
**Status:** Designed
**Session:** 2026-06-02-automation-journeys

**Decision:** EvaluateContact query filters by tenant-scoped Elasticsearch _id.

**Implementation:**
- Combine existing segment criteria query (already tenant-scoped), and
- _id term filter using ContactSearchDocument.ComposeEsId(tenantId, contactId)
- Use Elasticsearch count API and return matches = count > 0

**Rationale:**
- Exact id lookup avoids false positives and avoids scanning broad criteria matches
- Reuses established indexing convention from ContactManagementApi
- count is lightweight for boolean existence checks and keeps response payload minimal

---

### 2026-06-02: Automation Journeys — Email Sending Path

**By:** Email Sending Agent
**Date:** 2026-06-02
**Status:** Designed
**Session:** 2026-06-02-automation-journeys

**Decision:** Journey single-send path reuses EmailSenderActor with dedicated configuration.

**Implementation:**
- Use a dedicated, DI-registered EmailSenderActor (journey-email-sender) for journey-triggered sends
- JourneyEmailTriggeredEventHandler fetches template HTML from EmailTemplateService (gRPC), rewrites links for tracking placeholders, parses Fluid template, builds ContactSearchDocument, and sends via SendEmail

**Consequences:**
- Campaign flow remains unchanged because coordinator actors and campaign messages are untouched
- Journey send throughput is isolated from campaign batch orchestration and consumer offsets are isolated via group id mail-journey-events-consumer
- Tracking/event path remains consistent with existing sender behavior (email sent/failed events still emitted through current publisher flow)

---

### 2026-06-02: EventCatalog Directory Structure and Infrastructure

**By:** Architect Agent, DevOps Engineering Agent
**Date:** 2026-06-02
**Status:** Designed
**Session:** 2026-06-02-automation-journeys

**Decision (consolidated):** EventCatalog for InboxHero is structured under docs/eventcatalog/ with four top-level directories and isolated npm workspace infrastructure.

**Directory Layout:**
\\\
docs/eventcatalog/
├── eventcatalog.config.js
├── CATALOG_PLAN.md
├── domains/           (4 bounded contexts)
├── services/          (10 services including AzureFunctions apps)
├── events/            (22 domain events/messages)
└── channels/          (6 Kafka topics)
\\\

**Bounded Context Domains:**
| Domain | Services |
|---|---|
| \ContactManagement\ | ContactManagementApi, SegmentationService, AzureFunctions.OutboxPublisher |
| \EmailDelivery\ | EmailTemplateService, CampaignService, EmailSendingService, CampaignService.AzureFunctions |
| \Analytics\ | AnalyticsService, EngagementProjectionService |
| \Platform\ | TenantManagementService |

**Infrastructure:**
- Keep the EventCatalog project as an isolated npm workspace at \docs/eventcatalog/\
- Commit \package-lock.json\ and use \
pm ci\ in CI for deterministic installs
- Build with \
pm run build\, which emits the static site into \docs/eventcatalog/dist\
- Use \.github/workflows/eventcatalog.yml\ on pushes to \main\ for \docs/eventcatalog/**\ changes
- Upload the generated \dist\ directory as a GitHub Pages artifact

**Rationale:**
- **Channels** are separated from events because multiple event types ride the same topic
- **AzureFunctions apps are modeled as services** because they are event producers in the architecture
- **Domains align with DDD bounded contexts** — not technical layers
- **\ApiGateway\ is excluded** — it has no event producers or consumers
- EventCatalog tooling is decoupled from .NET solution while versioning documentation source beside codebase
- Dedicated workflow gives fast feedback on catalog changes

**Known Gaps Flagged in Catalog:**
| Gap | Location |
|---|---|
| \ContactSchemaCreated\/\ContactSchemaUpdated\ have no consumers | \vents/ContactSchemaCreated\, \vents/ContactSchemaUpdated\ |
| \	emplate-events\ has no consumers | \channels/template-events.mdx\ |
| \TenantCreatedDomainEvent\ not wired to Kafka | \services/TenantManagementService/index.mdx\ |
| \InteractionProcessorService\ is empty/placeholder | \CATALOG_PLAN.md\ clarifications section |

---

### 2026-06-02: Architecture Review — Automation Journeys Plan (Blocking Issues)

**By:** Architecture Agent
**Date:** 2026-06-02
**Status:** APPROVED WITH REQUIRED CHANGES
**Session:** 2026-06-02-automation-journeys
**Reference:** \docs/add-automation-journeys-plan.md\

**Verdict:** The Automation Journeys plan is **sound in intent and broadly aligned with the InboxHero architecture**. Placing \AutomationJourney\ and \JourneyInstance\ inside CampaignService is the correct bounded-context decision. The event-driven execution model (contact event → segment evaluation → action dispatch) is the right pattern. However, **six blocking issues** must be resolved before implementation begins.

**Blocking Issues (Ready for Implementation):**

| # | Issue | Required Action | Owner |
|---|---|---|---|
| 1 | Contact events not in \Shared.Contracts\ | Promote to \Shared.Contracts\ as integration events | Backend Agent |
| 2 | \SendTransactionalEmailCommand\ violates Outbox Pattern | Replace with \JourneyEmailTriggeredEvent\ | Backend Agent + Domain Agent |
| 3 | No \journey-events\ topic defined | Add to \TopicNames.cs\ + AppHost + DLQ | Backend Agent + DevOps Agent |
| 4 | AppHost missing \contact-events\ wiring | Explicit topic dependency in AppHost | DevOps Agent |
| 5 | \JourneyInstance\ race-unsafe without DB constraint | Add unique constraint \(JourneyId, ContactId)\ | Backend Agent |
| 6 | \EvaluateContactAgainstSegment\ proto missing | Define new \valuateContact.proto\ | SegmentationService team |

**Non-Blocking Improvements (Tracked Separately):**
- EventCatalog entries for new events
- N+1 gRPC call optimization (batch evaluation)
- \JourneyInstance\ aggregate boundary clarification

---

### 2026-06-02: Architecture Review — Smart Import Engine (Completed, Reference Only)

**By:** Architecture Agent (Copilot)
**Date:** 2026-06-02
**Status:** APPROVED — Fixes Applied
**Branch:** \eature/smart-import-engine\

**Summary:** Smart Import Engine architectural audit completed. Feature is architecturally sound but had **one critical bug** (cross-partition Cosmos DB query) and **two DDD compliance gaps** (IAggregateRoot, domain events) — all remediated in the branch.

**Findings (All Fixed):**
- 🔴 CRITICAL: Cross-partition Cosmos DB query → Fixed with \ImportJobQueueItem\ record carrying both JobId and TenantId
- 🟡 DDD: ImportJob missing IAggregateRoot → Fixed
- 🟡 DDD: Missing domain events (ImportJobStarted, ImportJobCompleted, ImportJobFailed) → Fixed

**Architectural Debt (Deferred):**
- Import events riding \contact-events\ topic (semantic pollution) → Phase 2: create \import-events\ topic
- Per-row SaveChangesAsync at scale → Phase 3: bulk import path for large files

---

### 2026-06-02: Security Review — Smart Import Engine (Completed, Reference Only)

**By:** Security Agent
**Date:** 2026-05-31
**Status:** ✅ All HIGH findings remediated
**Branch:** \eature/smart-import-engine\

**Summary:** Smart Import Engine security audit found **2 HIGH**, **2 MEDIUM** findings — all HIGH findings remediated.

**High Findings (Fixed):**
- File-type validation missing → Added MIME type allowlist + extension check
- No file size limit → Added 50 MB limit with pre-blob checks

**Medium Findings (Fixed):**
- Blob path traversal via unsanitized filename → Added \SanitizeFileName\ method
- Cross-partition Cosmos DB query → Introduced \ImportJobQueueItem\ to carry partition key

**Follow-up Items (Deferred):**
- \ColumnMappings\ values need server-side allowlist validation
- Per-tenant import rate limiting not yet implemented
- CSV content sniffing for spoofed MIME types

---

### 2026-05-30: User Directive — Testing Philosophy

**By:** George Botezat (via Copilot Coding Agent)
**Date:** 2026-05-30
**Scope:** Team Testing Practice

**Directive:** If a test requires mocking an external service (database, Kafka, Redis, HTTP client, Elasticsearch), write an integration test instead. Mocking infrastructure is a test smell — it means the test boundary is wrong. NSubstitute is reserved for domain interfaces and pure logic only.

**Why:** Mocking infrastructure obscures real behavior and leads to tests that pass while production fails. Integration tests with real infrastructure (or shared in-memory doubles) validate actual system behavior.

---

