# Keycloak Authentication — Implementation Guide

> Step-by-step guide for adding Keycloak authentication to InboxHero, designed to be executed through the Squad.

---

## 🚀 One-shot prompt — paste this into Copilot Chat

This single prompt hands the entire feature to the Squad Coordinator. It will run the Design Review ceremony, spawn all agents in the correct order, and run a Retrospective if anything fails.

```
Team, implement Keycloak authentication for InboxHero end-to-end.

## Goal
Add Keycloak OIDC authentication so that:
1. The Angular app authenticates users via Keycloak and attaches a Bearer JWT to every API request
2. The ApiGateway (YARP) validates the JWT, extracts the tenant_id claim, and forwards it as X-Tenant-Id header to downstream services
3. Backend services activate the existing ITenantContext infrastructure (already built in InboxHero.Shared, just not registered)

## Context
Read docs/guides/keycloak-authentication.md for full context, existing infrastructure, and design decisions before spawning any agent.

Key facts:
- ITenantContext / CurrentTenantContext / TenantMiddleware already exist in src/Shared/InboxHero.Shared/TenantContext/ — just not registered
- ApiGateway uses YARP and already has a hardcoded X-Tenant-Id header transform in appsettings.Development.json — replace it with real JWT claim extraction
- Angular has an existing api.interceptor.ts (adds base URL) and error.interceptor.ts (handles 401/403) — add a new auth.interceptor.ts alongside them
- Default branch is master, not main

## Ceremonies
- Run a Design Review BEFORE spawning any implementation agents (Architect facilitates, all agents involved)
- Run a Retrospective if any phase fails

## Phase order (must be sequential — each phase unblocks the next)

### Phase 1 — DevOps ⚙️: Keycloak in Aspire
Add Keycloak as a container resource in src/Aspire/InboxHero.AppHost/Program.cs.
- Use quay.io/keycloak/keycloak Docker image, port 8080 for dev
- Mount a realm-export JSON at src/Aspire/InboxHero.AppHost/keycloak/realm-export.json
- Realm name: "inboxhero"
- Two clients: "inboxhero-web" (public, PKCE, SPA) and "inboxhero-api" (bearer-only)
- Custom user attribute "tenant_id" mapped to a JWT claim
- Test user: admin@inboxhero.local / password, tenant_id = "08fa3a83-ceec-411c-90f8-fff7b98f27af"
- Wire Keycloak URL to ApiGateway and Web app via Aspire config (environment variables, not hardcoded)

### Phase 2 — Backend 🔧: JWT validation in ApiGateway
Update src/Services/InboxHero.ApiGateway/Program.cs:
- Add Microsoft.AspNetCore.Authentication.JwtBearer
- Validate against Keycloak (Authority from Aspire config, audience "inboxhero-api")
- Create middleware that extracts the tenant_id JWT claim and sets X-Tenant-Id on downstream requests
- Remove the hardcoded tenant-id transform from appsettings.Development.json
- Unauthenticated requests → 401; missing tenant_id claim → 400
- Health/alive/openapi endpoints remain unauthenticated

Then Security 🔒 reviews the JWT setup (token validation completeness, CORS scope, claim extraction safety, no secrets in code).

### Phase 3 — Backend 🔧: Activate tenant context in services
In each service Program.cs, add:
  builder.Services.AddTenantContext();
  app.UseTenantContext();

Services: ContactManagementApi, SegmentationService, EmailTemplateService, CampaignService, AnalyticsService, EmailSendingService.

### Phase 4 — Frontend ⚛️: Angular Keycloak OIDC
- Install keycloak-angular and keycloak-js
- Create src/app/core/auth/ with auth.service.ts, auth.guard.ts, auth.interceptor.ts
- Initialize Keycloak in app.config.ts via APP_INITIALIZER (check-sso on startup, PKCE flow)
- Add auth guard to all routes in app.routes.ts
- Update environment.ts / environment.prod.ts with Keycloak URL
- Add user menu (name, logout) to sidebar or header
- Use Angular 21 patterns: standalone components, signals, functional guards — no NgModules
- Keycloak URL/realm/clientId come from environment config, not hardcoded

### Phase 5 — Architect 🏗️: Architecture review
Verify:
- Auth boundary is only at ApiGateway (no JWT in backend services)
- tenant_id flows: JWT claim → gateway → X-Tenant-Id header → TenantMiddleware → ITenantContext
- No shared auth database; no domain events for auth (auth is infrastructure not domain)
- Aspire wiring correct, CORS scoped (not AllowAnyOrigin in production shape)

### Phase 6 — Testing 🧪: Tests
Integration tests (Aspire fixtures):
- Gateway rejects missing JWT → 401
- Gateway rejects expired JWT → 401
- Gateway rejects JWT without tenant_id → 400
- Gateway forwards valid tenant_id as X-Tenant-Id header
- Services reject requests without X-Tenant-Id → 400

Unit tests (xUnit + NSubstitute):
- TenantMiddleware correctly reads / rejects headers
- JWT tenant claim extraction logic
- Auth guard redirects unauthenticated users

## Done when
- User opens http://localhost:4200 → redirected to Keycloak login
- Logs in as admin@inboxhero.local → returns to app → all API calls succeed
- curl http://localhost:5000/api/contacts (no token) → 401
- curl http://localhost:5000/api/contacts (valid token) → 200
```

---

## Overview

### What we're building

```
┌──────────┐    OIDC     ┌───────────┐   JWT verify    ┌──────────────┐   X-Tenant-Id   ┌──────────────┐
│ Angular  │◄───────────►│ Keycloak  │                 │  ApiGateway  │───────────────►│  Services    │
│ Web App  │  login/token│  (IdP)    │                 │  (YARP)      │   + claims      │  (backend)   │
│          │─────────────┼───────────┼──── JWT ────────►│  authorize   │                │              │
└──────────┘             └───────────┘                 └──────────────┘                └──────────────┘
```

- **Angular** → authenticates users via Keycloak OIDC, attaches JWT to every request
- **ApiGateway** → validates JWT, extracts tenant-id from claims, enforces authorization
- **Backend services** → receive `X-Tenant-Id` header (unchanged from current pattern), never see JWTs

### What already exists

| Component | Status | Location |
|-----------|--------|----------|
| `ITenantContext` / `CurrentTenantContext` | ✅ Built, not registered | `src/Shared/InboxHero.Shared/TenantContext/` |
| `TenantMiddleware` (reads `X-Tenant-Id` header) | ✅ Built, not registered | `src/Shared/InboxHero.Shared/TenantContext/` |
| `AddTenantContext()` extension | ✅ Built, not called | `src/Shared/InboxHero.Shared/Extensions/` |
| YARP gateway with dev tenant-id injection | ✅ Hardcoded in `appsettings.Development.json` | `src/Services/InboxHero.ApiGateway/` |
| Error interceptor (handles 401/403) | ✅ Built | `src/Web/InboxHero.Web/src/app/core/interceptors/` |
| Auth guards / auth service in Angular | ❌ Missing | — |
| Keycloak instance | ❌ Missing | — |
| JWT validation in ApiGateway | ❌ Missing | — |

### Design decisions

1. **Auth boundary = ApiGateway only.** Backend services trust the gateway. They receive tenant-id as a header, never validate JWTs themselves.
2. **Keycloak runs in Aspire** for local dev (container). Production uses a managed Keycloak or external IdP.
3. **Tenant-id lives in the JWT** as a custom claim (`tenant_id`). The gateway extracts it and forwards as `X-Tenant-Id`.
4. **No auth-related domain events.** Authentication is infrastructure, not domain logic — it doesn't touch Kafka.

---

## Step-by-step implementation

### Phase 1 — Infrastructure: Keycloak in Aspire

> **Squad agent:** DevOps ⚙️
> **Files touched:** `src/Aspire/InboxHero.AppHost/Program.cs`, new Keycloak config

**What to ask DevOps:**

```
@DevOps, add Keycloak to the Aspire AppHost as a container resource.

Requirements:
- Use the official Keycloak Docker image (quay.io/keycloak/keycloak)
- Expose on port 8080 (HTTP) for local dev
- Mount a realm-export JSON file for automatic realm/client configuration
- The realm should be named "inboxhero"
- Create two clients:
  1. "inboxhero-web" (public client, PKCE, for Angular SPA)
  2. "inboxhero-api" (bearer-only, for API Gateway JWT validation)
- Add a custom user attribute "tenant_id" mapped to a JWT claim
- Create a test user: admin@inboxhero.local / password with tenant_id = "08fa3a83-ceec-411c-90f8-fff7b98f27af"
- Wire the Keycloak resource so ApiGateway and Web can reference it
- Use Aspire.Hosting.Keycloak if available, otherwise raw container
```

**Expected output:**
- Keycloak container in Aspire dashboard
- Realm import file at `src/Aspire/InboxHero.AppHost/keycloak/realm-export.json`
- ApiGateway and Web get Keycloak URL via Aspire service discovery

**Verify:** Open `http://localhost:8080` → Keycloak admin console loads → "inboxhero" realm exists

---

### Phase 2 — API Gateway: JWT validation + tenant extraction

> **Squad agents:** Backend 🔧 (primary), Security 🔒 (review)
> **Files touched:** `src/Services/InboxHero.ApiGateway/Program.cs`, `appsettings.json`, new middleware

**What to ask Backend:**

```
@Backend, add JWT Bearer authentication to the ApiGateway.

Requirements:
- Add Microsoft.AspNetCore.Authentication.JwtBearer
- Configure JWT validation against Keycloak:
  - Authority: Keycloak URL from Aspire config (e.g., http://localhost:8080/realms/inboxhero)
  - Audience: "inboxhero-api"
  - Validate issuer, audience, and lifetime
  - In development, allow HTTP metadata endpoint (no HTTPS requirement)
- Add an authorization policy "RequireAuthenticated" applied to all YARP routes
- Create middleware that extracts "tenant_id" claim from the validated JWT
  and sets the X-Tenant-Id header on the downstream request (replacing the
  current hardcoded transform in appsettings.Development.json)
- Keep the existing health/alive/openapi endpoints unauthenticated
- Keep CORS configured for the Angular app origin

Configuration should come from IConfiguration, not hardcoded values.
The Keycloak URL should be injectable via Aspire environment variables.
```

**Then ask Security to review:**

```
@Security, review the JWT authentication setup in ApiGateway.

Check for:
- Token validation completeness (issuer, audience, lifetime, signature)
- Clock skew configuration
- CORS security (no AllowAnyOrigin in production)
- Whether health endpoints are correctly excluded from auth
- Tenant-id claim extraction safety (what if claim is missing?)
- No secrets in source code
```

**Expected output:**
- `Program.cs` with `AddAuthentication().AddJwtBearer()` configured
- New middleware or YARP transform that maps JWT `tenant_id` claim → `X-Tenant-Id` header
- Hardcoded tenant-id transform removed from `appsettings.Development.json`
- Unauthenticated requests get 401

**Verify:** `curl http://localhost:5000/api/contacts` → 401 Unauthorized

---

### Phase 3 — Activate tenant context in backend services

> **Squad agent:** Backend 🔧
> **Files touched:** All service `Program.cs` files

**What to ask Backend:**

```
@Backend, register the tenant context in all backend services.

The shared TenantContext infrastructure already exists in InboxHero.Shared
but is not registered in any service. For each service, add:

  builder.Services.AddTenantContext();

And in the middleware pipeline:

  app.UseTenantContext();

Services to update:
- ContactManagementApi
- SegmentationService
- EmailTemplateService
- CampaignService
- AnalyticsService
- EmailSendingService (if applicable — check if it receives HTTP requests)

The TenantMiddleware reads X-Tenant-Id from the request header (set by
ApiGateway) and populates the scoped CurrentTenantContext. This is already
built — just needs to be registered.

Do NOT add JWT validation to these services. They trust the gateway.
```

**Expected output:**
- Each service's `Program.cs` calls `AddTenantContext()` and `UseTenantContext()`
- `ITenantContext` is injectable in any handler/endpoint
- Missing or invalid tenant-id returns 400 (from existing TenantMiddleware)

**Verify:** Services reject direct requests without `X-Tenant-Id` header → 400

---

### Phase 4 — Angular: Keycloak OIDC integration

> **Squad agent:** Frontend ⚛️
> **Files touched:** `package.json`, `app.config.ts`, new auth files, route guards

**What to ask Frontend:**

```
@Frontend, add Keycloak authentication to the Angular app.

Requirements:
- Install keycloak-angular and keycloak-js packages
- Create an auth module/service in src/app/core/auth/:
  - auth.service.ts — wraps KeycloakService, exposes login/logout/isAuthenticated/getToken/getTenantId
  - auth.guard.ts — functional route guard that redirects unauthenticated users to Keycloak login
  - auth.interceptor.ts — HTTP interceptor that attaches Bearer token to all API requests
- Initialize Keycloak in app.config.ts using APP_INITIALIZER:
  - Keycloak URL from environment config
  - Realm: "inboxhero"
  - Client: "inboxhero-web"
  - Use PKCE flow (standard for SPAs)
  - On init: check-sso (silent SSO check, don't force login on every page load)
  - If not authenticated on protected route, redirect to Keycloak login
- Add auth guard to all routes in app.routes.ts (except a future /login or /public route)
- Update environment.ts and environment.prod.ts with Keycloak URL:
  - Dev: http://localhost:8080
  - Prod: placeholder
- Add a user menu component in the sidebar or header showing:
  - User name (from token)
  - Tenant name (if available)
  - Logout button
- The existing error.interceptor.ts already handles 401 — make sure it
  triggers Keycloak re-login on 401 responses

Follow Angular 21 patterns: standalone components, signals, functional guards.
Do NOT use NgModules.
```

**Expected output:**
- `src/app/core/auth/` with auth.service.ts, auth.guard.ts, auth.interceptor.ts
- Keycloak initializes on app startup
- Unauthenticated users redirected to Keycloak login page
- Authenticated requests carry `Authorization: Bearer <token>`
- User menu with logout button

**Verify:** Open `http://localhost:4200` → redirected to Keycloak login → login as test user → return to app → API calls succeed

---

### Phase 5 — Architecture review

> **Squad agent:** Architect 🏗️
> **Files touched:** None (review only)

**What to ask Architect:**

```
@Architect, review the Keycloak authentication implementation across the stack.

Verify:
1. Auth boundary is correctly at the ApiGateway — no JWT validation in backend services
2. Tenant-id flows correctly: JWT claim → gateway extraction → X-Tenant-Id header → TenantMiddleware → ITenantContext
3. No shared auth database — Keycloak is independent
4. The implementation doesn't violate existing architectural patterns:
   - No HTTP calls between services (only Kafka + gRPC)
   - No domain events for auth (auth is infrastructure)
   - Vertical Slice Architecture preserved
5. Aspire wiring is correct — Keycloak accessible to gateway and web app
6. CORS is properly scoped (not AllowAnyOrigin in production)
7. Development vs production configuration is clean
```

---

### Phase 6 — Testing

> **Squad agent:** Testing 🧪
> **Files touched:** New test files

**What to ask Testing:**

```
@Testing, add tests for the Keycloak authentication flow.

Integration tests needed:
1. ApiGateway rejects requests without JWT → 401
2. ApiGateway rejects requests with expired JWT → 401
3. ApiGateway rejects requests with JWT missing tenant_id claim → 400 or 403
4. ApiGateway extracts tenant_id from valid JWT and forwards as X-Tenant-Id header
5. Backend services reject requests without X-Tenant-Id header → 400
6. Backend services accept requests with valid X-Tenant-Id header

Unit tests needed:
1. Tenant extraction middleware correctly reads X-Tenant-Id header
2. Tenant extraction middleware rejects missing/invalid tenant-id
3. JWT tenant claim extraction logic

Use .NET Aspire testing fixtures for integration tests.
Use xUnit + NSubstitute for unit tests.
For JWT test tokens, create a test helper that generates tokens signed
with a test key (no real Keycloak needed for unit tests).
```

---

## Using the Squad — how it works

### First time setup

1. Open GitHub Copilot Chat (VS Code or CLI)
2. The Squad Coordinator agent (`squad.agent.md`) handles routing automatically
3. Address agents by name with `@AgentName` or just describe the work — the coordinator routes it

### Running each phase

Each phase above includes a ready-to-paste prompt. Copy the prompt, paste it into Copilot Chat:

```
@DevOps, add Keycloak to the Aspire AppHost as a container resource...
```

The coordinator will:
1. Acknowledge immediately ("DevOps is on it — setting up Keycloak container")
2. Spawn the appropriate agent in the background
3. The agent reads its charter, decisions, and relevant skills before starting
4. Return the results when done

### Multi-agent phases

When a phase involves multiple agents (e.g., Phase 2: Backend + Security), run them sequentially:

1. First ask Backend to implement
2. Wait for completion
3. Then ask Security to review

Or ask the coordinator to orchestrate:

```
Team, implement JWT authentication in the ApiGateway and have Security review it.
```

### Tracking decisions

After each phase, the Scribe agent (running silently in background) will:
- Log what was done to `.squad/log/`
- Merge any decisions agents made into `.squad/decisions.md`
- Update agent history files

You can check progress:

```
What did the team do?        → Coordinator summarizes recent work
Show me the decisions         → Reads .squad/decisions.md
What's the current focus?     → Reads .squad/identity/now.md
```

### If something goes wrong

After a failure, the coordinator runs a **Retrospective** ceremony (from `.squad/ceremonies.md`):
- Architect facilitates
- Root cause analysis
- Action items for next iteration

You can also trigger it manually:

```
Run a retro on the auth implementation.
```

---

## Phase execution order

```
Phase 1 (DevOps)        → Keycloak in Aspire
  │
Phase 2 (Backend+Sec)   → API Gateway JWT + tenant extraction
  │
Phase 3 (Backend)       → Activate tenant context in services
  │
Phase 4 (Frontend)      → Angular Keycloak OIDC
  │
Phase 5 (Architect)     → Architecture review
  │
Phase 6 (Testing)       → Integration + unit tests
```

Phases 1–3 are backend-focused and must be sequential.
Phase 4 (Angular) can start in parallel with Phase 3 once Phase 1 is done (needs Keycloak running).
Phases 5–6 run after implementation is complete.

---

## Configuration reference

### Environment variables (set by Aspire)

| Variable | Used by | Value (dev) |
|----------|---------|-------------|
| `Keycloak__Url` | ApiGateway, Web | `http://localhost:8080` |
| `Keycloak__Realm` | ApiGateway, Web | `inboxhero` |
| `Keycloak__ClientId` (web) | Web | `inboxhero-web` |
| `Keycloak__ClientId` (api) | ApiGateway | `inboxhero-api` |

### Keycloak realm configuration

| Setting | Value |
|---------|-------|
| Realm | `inboxhero` |
| Web client | `inboxhero-web` (public, PKCE) |
| API client | `inboxhero-api` (bearer-only) |
| Custom claim | `tenant_id` (mapped from user attribute) |
| Test user | `admin@inboxhero.local` / `password` |
| Test tenant | `08fa3a83-ceec-411c-90f8-fff7b98f27af` |

### Request flow after implementation

```
1. User opens Angular app
2. App initializes Keycloak → silent SSO check
3. If not authenticated → redirect to Keycloak login
4. User logs in → Keycloak returns JWT with tenant_id claim
5. Angular stores token, attaches to every API request as Bearer header
6. Request hits ApiGateway (YARP)
7. Gateway validates JWT (signature, expiry, audience)
8. Gateway extracts tenant_id claim → sets X-Tenant-Id header
9. YARP forwards to backend service with X-Tenant-Id header
10. Backend TenantMiddleware reads header → populates ITenantContext
11. Handler/endpoint uses ITenantContext.TenantId for data scoping
```
