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
