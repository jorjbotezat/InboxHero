# History — Architect

> Learnings and context accumulated from working on InboxHero.

*No history recorded yet. This file will be updated as the agent works on the project.*

## Learnings

### 2026-04-16: Keycloak Auth Wiring Review (PR: auth wiring for all services)

**Context:** Reviewed Keycloak auth wiring extension methods, ClaimsTransformation, 5 newly-secured services, Cosmos DB TTL change, and realm export changes.

**Key findings:**

1. **`MapDefaultEndpoints()` does NOT call `UseTenantContext()`** — the decisions.md decision "UseTenantContext is in MapDefaultEndpoints" was aspirational but never implemented in the actual `Extensions.cs`. Each service calls it explicitly before `MapDefaultEndpoints()`. This is correct and working but contradicts decisions.md. Internal-only services (EngagementProjectionService, EmailSendingService) intentionally omit it.

2. **`AddTenantContext()` is called 3 times per service**: once in `AddServiceDefaults()`, once in `AddInboxHeroAuth()`, and once explicitly in each service `Program.cs`. Safe due to `TryAddScoped`, but the explicit call is redundant and should be removed from service Program.cs files.

3. **Cosmos DB TTL is a split concern**: The `OutboxMessageEntityCosmosDbTypeConfiguration` is used by EF Core to create Cosmos containers. `HasDefaultTimeToLive(-1)` sets the container to support per-document TTL. `builder.Ignore(c => c.TimeToLive)` prevents EF Core from writing the `ttl` field. **Both settings can and should coexist.** The `InboxHero.AzureFunctions.OutboxPublisher` writes `_ttl` to processed outbox documents via its own `OutboxMessageDocument` model (using Cosmos SDK directly). For Cosmos to honor those `_ttl` values, the container needs `defaultTimeToLive = -1`. Removing `HasDefaultTimeToLive(-1)` without restoring it causes TTL to silently fail in fresh environments.

4. **`KeycloakRolesClaimsTransformation` creates a single-identity `ClaimsPrincipal`** — uses `new ClaimsPrincipal(clonedIdentity)` which only carries the primary identity. If the JWT middleware ever produces multi-identity principals (e.g., combined auth schemes), secondary identities are dropped. Not a practical issue today.

5. **`WithKeycloakAuth()` correctly uses the `http` endpoint** for injecting `Keycloak__auth-server-url` — this allows `AddKeycloakWebApiAuthentication` to use the correct runtime URL, and `RequireHttpsMetadata = false` in dev prevents the JWT middleware from crashing on HTTP Keycloak.

6. **`inboxhero-api-audience` protocol mapper is critical** — without it, `aud` claim doesn't include `inboxhero-api`, causing JWT Bearer validation to reject all tokens from the SPA.

7. **Services previously without Keycloak wiring were not functionally unprotected in dev** — they fell back to `http://localhost:18080` in appsettings.json, which worked locally. But the fix is correct for containerized and production deployments.

8. **`EngagementProjectionService` and `EmailSendingService` correctly omit Keycloak wiring** — they are internal event-processing services without user-facing authenticated endpoints.

### 2026-04-18: C# EditorConfig Enforcement Review

**Context:** Reviewed `.editorconfig` against `Directory.Build.props` for build-time C# enforcement.

**Key findings:**

1. **`IDE0005` must stay out of build while `GenerateDocumentationFile=false`** — with `TreatWarningsAsErrors=true` and `EnforceCodeStyleInBuild=true`, enabling `IDE0005` causes Roslyn build failures before normal C# analysis. If the repo keeps XML documentation file generation off, `.editorconfig` must set `dotnet_diagnostic.IDE0005.severity = none`.

2. **Static private/internal field naming is not standardized enough to enforce** — sampled source files in `src\Shared\InboxHero.Shared\`, `src\Services\InboxHero.AnalyticsService\`, and related services use both PascalCase and `_camelCase` static fields, with no meaningful `s_` convention. A dedicated static-field rule therefore creates architectural noise instead of a stable contract; keep it disabled until the codebase converges on a single convention.

3. **Relevant control points are centralized** — C# build enforcement comes from `Directory.Build.props`, while analyzer behavior is driven from the repo-root `.editorconfig`. Future style changes should be validated against both files together, not in isolation.

### 2026-04-18: Private Static Field Naming Preference

**Context:** Updated `.editorconfig` after the user rejected the `s_` prefix for private/internal static fields.

**Key findings:**

1. **The clean Roslyn-compatible approach is an explicit opt-out rule, not a replacement prefix** — keep the broader `_camelCase` rule for private/internal fields, and add a more specific private/internal static-field rule with `severity = none` so static members are excluded from enforced renames.

2. **The source tree still mixes static naming styles** — examples include PascalCase static fields in `src\Shared\InboxHero.Shared\Kafka\KafkaEventsHandler.cs` and underscore-prefixed static fields in `src\Shared\InboxHero.Shared\TenantContext\TenantMiddleware.cs`. Until that converges, architecture should prefer “no enforced static convention” over a synthetic `s_` standard.

### 2026-04-18: EditorConfig Resolution Completed

📌 **Team update (2026-04-18T20:42:40Z):** .editorconfig has been refactored to remove the s_ prefix rule for static fields. Private/internal field naming is now consolidated under _camelCase for both static and non-static fields. CA1018–CA2245 and IDE0011–IDE2000 analyzer diagnostics have been added. Change validated against InboxHero.Shared. Branch: chore/editorconfig-rules. Status: Ready for merge. Note: Pre-existing MailKit vulnerability prevents full solution restore (out of scope).
