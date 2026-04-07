# Decisions

> Team decisions that affect the whole squad. Agents read this before starting work.

---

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
