# Implement Authentication, Authorization & TenantManagementService

Use this as a step-by-step guide. Copy each prompt block into GitHub Copilot Chat,
prefixed with the specified `@agent-name`. Complete each step before moving to the next.

> **Architecture reference:** `docs/auth-architecture.md`
> All agents must read this document before starting their work. It is the authoritative
> source of truth for the InboxHero security model.

---

## Prerequisites

- [ ] All agents are visible in Copilot Chat (`@` dropdown shows all agents)
- [ ] You're on a feature branch: `git checkout -b feature/auth-tenant-management`
- [ ] Aspire AppHost runs: `dotnet run --project src/Aspire/InboxHero.AppHost`
- [ ] Node.js 20+ is installed (required for Angular frontend)
- [ ] Docker is running (Keycloak will be added as a container via Aspire)

---

## Codebase Context (what already exists)

| What | Where | Status |
|---|---|---|
| `ResourceNames.cs` | `src/Aspire/InboxHero.Shared.Aspire/ResourceNames.cs` | ✅ Exists — needs `TenantManagementService`, `TenantManagementDb`, `Keycloak` added |
| `ResourceNames.Services` | `src/Aspire/InboxHero.Shared.Aspire/ResourceNames.cs` | ✅ Exists — needs `TenantManagementService = "inboxhero-tenantmanagementservice"` |
| `ApiGateway` (YARP) | `src/Gateway/` | ✅ Exists — needs JWT validation middleware + route for TenantManagementService |
| `InboxHero.Shared` | `src/Shared/InboxHero.Shared/` | ✅ Exists — needs `ITenantContext`, `TenantMiddleware`, `TenantRoleRequirement` added |
| `InboxHero.Shared.Kernel` | `src/Shared/InboxHero.Shared.Kernel/` | ✅ Exists — base domain types |
| Angular App | `src/Web/InboxHero.Web/` | ✅ Exists — needs OIDC integration + login page |
| `app.routes.ts` | `src/Web/InboxHero.Web/src/app/app.routes.ts` | ✅ Exists — needs auth guards + `auth/callback` route |
| `styles.scss` | `src/Web/InboxHero.Web/src/styles.scss` | ✅ Exists — InboxHero brand colors defined here (use for login page) |

### InboxHero Brand Colors (from `styles.scss`)

```scss
--color-primary: #14b8a6;         /* teal — primary actions */
--color-primary-dark: #0f766e;    /* teal dark — hover states */
--color-primary-light: #5eead4;   /* teal light — accents */
--color-sidebar-bg: #1f2937;      /* dark charcoal — sidebar/header backgrounds */
--color-sidebar-hover: #374151;   /* lighter charcoal — hover on dark backgrounds */
/* Background: #f5f5f5, Cards: white, Font: Roboto */
```

### JWT `memberships` Claim Structure

```json
{
  "memberships": [
    { "tid": "tenant-guid-1", "roles": ["TenantOwner"] },
    { "tid": "tenant-guid-2", "roles": ["Analyst"] }
  ]
}
```

### RBAC Roles

| Role | Scope |
|---|---|
| `PlatformAdmin` | Global — all tenants |
| `TenantOwner` | Tenant-level — full control |
| `CampaignManager` | Tenant-level |
| `TemplateDesigner` | Tenant-level |
| `Approver` | Tenant-level |
| `Developer` | Tenant-level |
| `Analyst` | Tenant-level |
| `ContactManager` | Tenant-level |

---

## Step 1 — Architecture Review

**Agent:** `@architecture-agent`

```
Review docs/auth-architecture.md and validate the authentication and authorization design
against the InboxHero architecture rules.

Specifically verify:
1. TenantManagementService is correctly bounded (platform users vs marketing contacts —
   must never share database or model with ContactManagementApi).
2. The Backend-as-Proxy pattern for Keycloak Admin API calls is architecturally valid
   within the "no HTTP between services" rule (calling an external IdP is NOT an
   inter-service call — confirm this is acceptable).
3. TenantManagementService is request-driven only: no Kafka publishing, no Kafka consuming.
4. ITenantContext and TenantMiddleware belong in InboxHero.Shared (shared across all services).
5. The SQL Server database for TenantManagementService (invitation tokens, membership records)
   is the correct choice consistent with other request-driven services (CampaignService,
   EmailTemplateService both use SQL Server).
6. No existing service needs to be modified to share a database with TenantManagementService.

Output a validation summary: confirm each point or flag issues.
```

**Expected output:** Validation sign-off or list of architectural issues to resolve.

---

## Step 2 — Register Keycloak & TenantManagementService in Aspire AppHost

**Agent:** `@devops-agent`

```
Register Keycloak and TenantManagementService in the Aspire AppHost.
Architecture reference: docs/auth-architecture.md

Changes required:

1. src/Aspire/InboxHero.Shared.Aspire/ResourceNames.cs:
   - Add constant: Keycloak = "keycloak" (top-level, alongside Kafka, Redis, etc.)
   - Add constant: TenantManagementDb = "inboxhero-TenantManagementDb" (alongside other Db constants)
   - Add to Services class: TenantManagementService = "inboxhero-tenantmanagementservice"

2. src/Aspire/InboxHero.AppHost/Program.cs:
   - Add Keycloak container using Aspire's Keycloak integration:
       var keycloak = builder.AddKeycloak(ResourceNames.Keycloak, port: 18080)
           .WithLifetime(ContainerLifetime.Persistent);
   - Add SQL Server database for TenantManagement:
       var tenantManagementDb = sqlServer.AddDatabase(ResourceNames.TenantManagementDb);
   - Add TenantManagementService project:
       builder.AddProject<Projects.InboxHero_TenantManagementService>(
               ResourceNames.Services.TenantManagementService)
           .WithReference(tenantManagementDb).WaitFor(tenantManagementDb)
           .WithReference(keycloak).WaitFor(keycloak);
   - Add ApiGateway reference to keycloak for JWKS endpoint:
       .WithReference(keycloak)

3. Directory.Packages.props — add centrally managed NuGet versions if not already present:
   - Keycloak.AuthServices.Authentication (latest stable)
   - Keycloak.AuthServices.Authorization (latest stable)
   - Microsoft.AspNetCore.Authentication.JwtBearer (latest stable matching .NET 10)
   - angular-auth-oidc-client is npm — not here

Follow existing patterns in Program.cs (see how analyticsService and campaignService
are registered). Use WithLifetime(ContainerLifetime.Persistent) for Keycloak so realm
config persists across restarts.
```

**Expected output:** Updated `Program.cs`, `ResourceNames.cs`, `Directory.Packages.props`.

**Verify:**
```bash
dotnet build src/Aspire/InboxHero.AppHost
```

---

## Step 3 — Add Shared Auth Primitives to InboxHero.Shared

**Agent:** `@backend-engineering-agent`

```
Add the shared authentication and multi-tenant authorization primitives to
InboxHero.Shared following docs/auth-architecture.md.

This is shared infrastructure consumed by ALL services and the ApiGateway.
Create these files in src/Shared/InboxHero.Shared/Auth/:

1. ITenantContext.cs
   - Interface with: Guid TenantId { get; } and IReadOnlyList<string> Roles { get; }

2. TenantContext.cs
   - Sealed record implementing ITenantContext
   - Registered as Scoped in DI

3. TenantMiddleware.cs
   - ASP.NET Core middleware
   - Reads X-Tenant-Id header
   - Parses the `memberships` JWT claim (list of { tid, roles[] })
   - Validates that the authenticated user's `sub` has a membership for X-Tenant-Id
   - On success: populates ITenantContext for the scope
   - On failure: returns 403 Forbidden
   - Auto-inject X-Tenant-Id if only one membership exists (skip header requirement)

4. TenantRoleRequirement.cs + TenantRoleHandler.cs
   - IAuthorizationRequirement + AuthorizationHandler<TenantRoleRequirement>
   - Checks ITenantContext.Roles contains the required role
   - E.g.: policy "RequiresCampaignManager" → TenantRoleRequirement("CampaignManager")

5. AuthServiceCollectionExtensions.cs
   - Extension method: AddInboxHeroAuth(this IServiceCollection services, IConfiguration config)
   - Registers: AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(...)
   - Registers: AddAuthorization with named policies for each role
   - Registers: ITenantContext / TenantContext as Scoped
   - Registers: TenantRoleHandler in DI

6. MembershipClaim.cs
   - Record: MembershipClaim(string Tid, string[] Roles)
   - Used to deserialize the custom `memberships` JWT claim

Follow the modern C# coding standards used throughout InboxHero (records, sealed classes,
extension methods in ServiceCollectionExtensions pattern).
```

**Expected output:** All 6 files created in `src/Shared/InboxHero.Shared/Auth/`.

**Verify:**
```bash
dotnet build src/Shared/InboxHero.Shared
```

---

## Step 4 — Configure JWT Validation in ApiGateway

**Agent:** `@backend-engineering-agent`

```
Configure JWT Bearer validation in the ApiGateway (YARP proxy) following
docs/auth-architecture.md Section 4.

The ApiGateway is the entry point — it must validate every JWT before
forwarding requests to downstream services.

Changes needed in src/Gateway/ (locate the ApiGateway project):

1. Program.cs:
   - Call services.AddInboxHeroAuth(builder.Configuration) (from InboxHero.Shared)
   - Add app.UseAuthentication() and app.UseAuthorization() before UseYarp
   - Reference InboxHero.Shared project

2. appsettings.json (or appsettings.Development.json):
   - Add Keycloak JWT configuration:
     "Authentication": {
       "Authority": "http://localhost:18080/realms/inboxhero",
       "Audience": "inboxhero-api"
     }
   - In Development, use the Aspire Keycloak endpoint (injected via environment variable
     from AppHost WithReference(keycloak))

3. Route configuration: ensure YARP routes for TenantManagementService are added pointing
   to inboxhero-tenantmanagementservice using Aspire service discovery.

The gateway validates the JWT. Downstream services trust the forwarded identity
(they do NOT need to re-validate the JWT signature — they read claims from headers
forwarded by the gateway OR validate themselves if directly accessed).

Keep the gateway stateless. Do not store sessions.
```

**Expected output:** Updated ApiGateway `Program.cs` and config files.

---

## Step 5 — Scaffold TenantManagementService

**Agent:** `@backend-engineering-agent`

```
Create the TenantManagementService project following docs/auth-architecture.md.

This service owns:
- Invitation token lifecycle (create, validate, expire, revoke)
- Platform user provisioning in Keycloak via Admin API (Backend-as-Proxy)
- Tenant membership records

It does NOT publish to Kafka. It does NOT consume Kafka topics.
It does NOT share any database or model with ContactManagementApi.

1. Create src/Services/InboxHero.TenantManagementService/InboxHero.TenantManagementService.csproj:
   - SDK: Microsoft.NET.Sdk.Web
   - NuGet references (versions from Directory.Packages.props):
     Aspire.Microsoft.EntityFrameworkCore.SqlServer,
     Microsoft.EntityFrameworkCore.SqlServer,
     MediatR, MediatR.Extensions.Microsoft.DependencyInjection,
     Keycloak.AuthServices.Authentication,
     Keycloak.AuthServices.Authorization,
     Scrutor,
     InboxHero.Shared (project reference),
     InboxHero.Shared.Aspire (project reference),
     InboxHero.Shared.Kernel (project reference)

2. Domain models (no audit fields unless explicitly needed):
   - Invitation: Id (Guid), TenantId (Guid), InviteeEmail (string), Roles (string[]),
     Token (string — unique), ExpiresAt (DateTime UTC), ConsumedAt (DateTime? UTC),
     RevokedAt (DateTime? UTC), CreatedAt (DateTime UTC — needed for expiry logic)
   - TenantMembership: Id (Guid), TenantId (Guid), UserId (string — Keycloak sub),
     UserEmail (string), Roles (string[])

3. EF Core DbContext (TenantManagementDbContext):
   - SQL Server via Aspire connection string: ResourceNames.TenantManagementDb
   - Follow the EF Core patterns used in CampaignService and EmailTemplateService

4. Vertical Slice features to scaffold (Commands + Handlers + Endpoints — no logic yet):
   - Features/Invitations/CreateInvitation/
   - Features/Invitations/AcceptInvitation/
   - Features/Invitations/RevokeInvitation/
   - Features/Tenants/GetMembers/
   - Features/Tenants/RemoveMember/

5. Program.cs:
   - Call services.AddInboxHeroAuth(builder.Configuration) (from InboxHero.Shared)
   - Register DbContext, MediatR, Scrutor endpoint scanning
   - app.UseAuthentication(); app.UseAuthorization(); app.UseTenantMiddleware();
   - Add EF Core migration service pattern (follow EmailTemplateService)
   - Add to InboxHero.sln and InboxHero.slnx

The invitation flow (Section 5 of the architecture doc):
- CreateInvitation: TenantOwner calls API → create Shadow User in Keycloak Admin API
  (enabled: false) → store Invitation record with unique token (TTL 72h) → send email
  with acceptance link (email sending can be a TODO stub for now)
- AcceptInvitation: invitee returns from Keycloak login → validate token → enable user
  in Keycloak → add to Keycloak Group for TenantId → assign roles → mark token consumed
```

**Expected output:** Full project scaffold with domain models, DbContext, feature slice stubs, Program.cs.

**Verify:**
```bash
dotnet build src/Services/InboxHero.TenantManagementService
```

---

## Step 6 — Implement Invitation Handlers

**Agent:** `@backend-engineering-agent`

```
Implement the invitation logic in TenantManagementService following
docs/auth-architecture.md Section 5.

This service uses a Backend-as-Proxy pattern: it calls the Keycloak Admin API
on behalf of the frontend. This is NOT an inter-service HTTP call — it is a
call to an external IdP.

Use Keycloak.AuthServices.Authentication + IKeycloakClient (or HttpClient with
Keycloak Admin REST API) for Admin API operations.

Implement these handlers:

1. CreateInvitationHandler:
   - Require TenantOwner role (use TenantRoleRequirement)
   - Check if Keycloak user exists by email (GET /admin/realms/{realm}/users?email=)
   - If not exists: create Shadow User (POST /admin/realms/{realm}/users, enabled: false)
   - Generate cryptographically random token (32 bytes → Base64Url)
   - Store Invitation (TenantId, InviteeEmail, Roles, Token, ExpiresAt = UtcNow + 72h)
   - Return invitation link: {baseUrl}/accept-invitation?token={token}
   - (Email sending is a stub — log the link for now)

2. AcceptInvitationHandler:
   - Find Invitation by token, verify not expired, not consumed, not revoked
   - Enable user in Keycloak (PUT /admin/realms/{realm}/users/{id}, enabled: true)
   - Add user to Keycloak Group matching TenantId (PUT /admin/realms/{realm}/users/{id}/groups/{groupId})
   - Assign Client Roles within the group scope
   - Mark Invitation.ConsumedAt = UtcNow
   - Upsert TenantMembership record

3. RevokeInvitationHandler:
   - Require TenantOwner role
   - Set Invitation.RevokedAt = UtcNow

Use IHttpClientFactory for Keycloak Admin API calls. Register a named HttpClient
"keycloak-admin" with the Admin API base URL from configuration.

Keycloak Admin API base URL comes from Aspire service discovery / configuration:
"Keycloak:Authority" = "http://keycloak/realms/inboxhero"
Admin API base:        "http://keycloak" (no realm prefix for admin endpoints)
```

**Expected output:** All three handlers implemented with Keycloak Admin API calls.

---

## Step 7 — Add EF Core Migrations

**Agent:** `@data-engineering-agent`

```
Add Entity Framework Core migrations for TenantManagementService.

Project: src/Services/InboxHero.TenantManagementService
DbContext: TenantManagementDbContext
Tables: Invitations, TenantMemberships

Follow the migration pattern used in other services (check EmailTemplateService
and AnalyticsService for the dedicated migration host / migration service pattern).

The migration should:
1. Create Invitations table with all Invitation entity fields
   - Unique index on Token
   - Index on TenantId + InviteeEmail
2. Create TenantMemberships table
   - Unique index on TenantId + UserId
   - Roles stored as JSON column (use EF Core HasConversion or JSON column type)

Run the initial migration:
  dotnet ef migrations add InitialCreate --project src/Services/InboxHero.TenantManagementService

Verify:
  dotnet build src/Services/InboxHero.TenantManagementService
```

---

## Step 8 — Protect Existing Service Endpoints

**Agent:** `@security-agent`

```
Apply authentication and tenant authorization to existing service endpoints,
following docs/auth-architecture.md Sections 3 and 4.

The shared primitives (ITenantContext, TenantMiddleware, TenantRoleRequirement,
AddInboxHeroAuth) were added to InboxHero.Shared in Step 3.

For each of the following services, apply auth:
- InboxHero.CampaignService
- InboxHero.EmailTemplateService
- InboxHero.ContactManagementApi (API, not the AzureFunction)
- InboxHero.SegmentationService
- InboxHero.AnalyticsService

In each service's Program.cs:
1. Add project reference to InboxHero.Shared (if not already present)
2. Call services.AddInboxHeroAuth(builder.Configuration)
3. Add app.UseAuthentication(); app.UseAuthorization(); app.UseTenantMiddleware();

In each service's feature endpoints, apply the minimum required role:
- Campaign endpoints: require CampaignManager (or TenantOwner)
- Template endpoints: require TemplateDesigner (or TenantOwner)
- Contact endpoints: require ContactManager (or TenantOwner)
- Segment endpoints: require CampaignManager or ContactManager (or TenantOwner)
- Analytics read endpoints: require Analyst (or TenantOwner)

The EngagementProjectionService rebuild endpoint must require PlatformAdmin
(global role, not tenant-scoped) — add a separate PlatformAdmin policy.

Audit all endpoints and ensure no endpoint is left unauthenticated (except
the tracking pixel and click redirect in AnalyticsService — those use HMAC
signature validation instead of JWT).

For each service add to appsettings.json:
  "Authentication": {
    "Authority": "http://keycloak/realms/inboxhero",
    "Audience": "inboxhero-api"
  }
  (In Development, Aspire injects the actual Keycloak URL via service discovery)
```

**Expected output:** Auth applied to all existing services. No endpoint left unprotected.

---

## Step 9 — Angular OIDC Integration & Custom Login Page

**Agent:** `@frontend-engineering-agent`

```
Integrate Keycloak OIDC authentication into the InboxHero Angular 21 app and
create a branded login page.

Architecture reference: docs/auth-architecture.md

--- OIDC INTEGRATION ---

1. Install angular-auth-oidc-client:
   npm install angular-auth-oidc-client

2. Create src/app/core/auth/auth.config.ts:
   - Configure OIDC with Keycloak:
     authority: environment.keycloakUrl + '/realms/inboxhero'
     redirectUrl: window.location.origin + '/auth/callback'
     postLogoutRedirectUri: window.location.origin + '/login'
     clientId: 'inboxhero-web'
     scope: 'openid profile email'
     responseType: 'code'
     silentRenew: true
     useRefreshToken: true
     customParamsAuthRequest: { kc_locale: 'en' }

3. Create src/app/core/auth/auth.service.ts:
   - Wraps OidcSecurityService
   - Exposes: isAuthenticated$, userData$, getAccessToken(), login(), logout()
   - Extracts `memberships` claim from the ID token
   - Provides: currentTenantId(), hasRole(role: string): boolean

4. Create src/app/core/auth/auth.guard.ts:
   - CanActivateFn that checks isAuthenticated()
   - Redirects to login if not authenticated

5. Create src/app/core/auth/tenant-selector.guard.ts:
   - If user has multiple memberships, redirect to /select-tenant before proceeding
   - If user has one membership, set tenantId automatically

6. Create src/app/core/interceptors/auth.interceptor.ts:
   - Injects Bearer token into all outgoing API requests
   - Injects X-Tenant-Id header with the current tenant ID

7. Update src/app/app.routes.ts:
   - Add route: { path: 'auth/callback', component: AuthCallbackComponent }
   - Add route: { path: 'login', component: LoginComponent }
   - Add route: { path: 'select-tenant', component: TenantSelectorComponent }
   - Wrap all existing routes with canActivate: [authGuard]

8. Update src/app/app.config.ts:
   - Register provideAuth() from angular-auth-oidc-client
   - Register authInterceptor with provideHttpClient(withInterceptors([authInterceptor]))

--- CUSTOM LOGIN PAGE ---

Create src/app/features/auth/login/login.component.ts (standalone component):

The login page must:
- Match InboxHero branding exactly:
  Background: linear-gradient(135deg, #1f2937 0%, #0f766e 100%)
  Card: white, border-radius 12px, box-shadow, max-width 420px, centered
  Logo/brand text: "InboxHero" in #14b8a6 (teal primary), large, bold
  Tagline: "Your email marketing platform" in rgba(255,255,255,0.7)
  "Sign In" button: background #14b8a6, hover #0f766e, white text, full-width,
    border-radius 8px, height 48px, font-weight 500
  Button uses Roboto font (already global)
  Subtle animated gradient background using CSS @keyframes

- Content:
  InboxHero logo/icon (use a mail envelope mat-icon, color #14b8a6, size 48px)
  App name: "InboxHero"
  Tagline: "Streamline your email campaigns"
  "Sign in with your account" subtext
  Primary CTA button: "Sign In" → calls authService.login()
  Footer: "© 2025 InboxHero. All rights reserved." in rgba(255,255,255,0.5)

- The page should NOT show a username/password form — authentication is delegated
  entirely to Keycloak. The button redirects to the Keycloak login page.

Also create:
- src/app/features/auth/callback/auth-callback.component.ts
  Minimal component: shows a spinner while OIDC callback is processed,
  then redirects to dashboard. Use the InboxHero primary teal for the spinner.

- src/app/features/auth/tenant-selector/tenant-selector.component.ts
  Shows a list of tenants the user belongs to (from `memberships` claim).
  Card-based selection UI: each tenant is a clickable card showing the tenant name.
  Use the InboxHero card style (white, border-radius 8px, hover with teal border).
  On selection: stores tenantId in AuthService and navigates to /dashboard.

All new components are standalone (no NgModule). Use Angular Material components
(mat-card, mat-button, mat-spinner, mat-icon) and the existing Angular Material
theme already configured in styles.scss.
```

**Expected output:**
- `angular-auth-oidc-client` installed
- `AuthService`, `AuthGuard`, `authInterceptor` created
- `LoginComponent` with full InboxHero branding
- `AuthCallbackComponent` and `TenantSelectorComponent`
- Routes updated with auth guards

**Verify:**
```bash
cd src/Web/InboxHero.Web && npm run build
```

---

## Step 10 — Security Review

**Agent:** `@security-agent`

```
Perform a security review of the authentication and authorization implementation
against docs/auth-architecture.md Section 6 security invariants.

Verify each invariant:

1. No Cross-Tenant Leaks:
   - TenantMiddleware correctly rejects requests where the user's JWT memberships
     do not include the requested X-Tenant-Id
   - No service endpoint queries data without filtering by TenantId from ITenantContext
   - Test: a token with memberships [tenant-A] cannot access data for tenant-B

2. Privileged Rebuilds:
   - EngagementProjectionService rebuild endpoint requires PlatformAdmin role
   - TenantManagementService admin endpoints require appropriate roles

3. Statelessness:
   - No session state stored in any service
   - All permissions derived from JWT claims only

4. Invitation Token Security:
   - Tokens are cryptographically random (not predictable)
   - Tokens expire after 72 hours
   - Tokens are single-use (ConsumedAt prevents replay)
   - Revoked tokens are rejected

5. HMAC Tracking URLs (AnalyticsService):
   - Open pixel and click redirect bypass JWT auth (they use HMAC)
   - Ensure no other endpoint in AnalyticsService bypasses JWT auth

6. Keycloak Admin API:
   - Admin credentials (client_secret) are stored in configuration only
   - Never exposed in API responses or logs
   - HttpClient for Admin API has a dedicated named client with no auth token leakage

Report any violations found with file paths and line numbers.
```

**Expected output:** Security review report. All invariants confirmed or issues filed.

---

## Step 11 — Integration Testing

**Agent:** `@testing-agent`

```
Add integration tests for the authentication and tenant authorization layer.

Architecture reference: docs/auth-architecture.md

Use .NET Aspire testing (Microsoft.AspNetCore.Mvc.Testing + Aspire DistributedApplication
test fixture) following the existing test patterns in the tests/ directory.

Tests to write:

1. TenantMiddlewareTests:
   - Request without X-Tenant-Id header returns 400 (when user has multiple memberships)
   - Request with X-Tenant-Id not in user's memberships returns 403
   - Request with valid X-Tenant-Id sets ITenantContext correctly
   - User with single membership: X-Tenant-Id auto-injected

2. TenantRoleRequirementTests:
   - User with correct role for tenant: request succeeds (200)
   - User with role for different tenant: request fails (403)
   - PlatformAdmin bypasses tenant role check

3. InvitationTests (unit tests for handlers):
   - CreateInvitation: token is generated, expiry is 72h from now
   - AcceptInvitation: expired token returns error
   - AcceptInvitation: consumed token returns error
   - AcceptInvitation: revoked token returns error
   - RevokeInvitation: sets RevokedAt timestamp

Follow the test patterns in tests/ using xUnit and the existing fixture setup.
```

**Expected output:** Tests passing in `tests/` directory.

**Verify:**
```bash
dotnet test InboxHero.sln --filter "Category=Auth"
```

---

## Completion Checklist

- [ ] Step 1: Architecture validated
- [ ] Step 2: Keycloak + TenantManagementService registered in AppHost, builds green
- [ ] Step 3: Shared auth primitives in InboxHero.Shared, builds green
- [ ] Step 4: ApiGateway validates JWT, routes TenantManagementService
- [ ] Step 5: TenantManagementService project scaffolded, builds green
- [ ] Step 6: Invitation handlers implemented (create, accept, revoke)
- [ ] Step 7: EF Core migrations created and applied
- [ ] Step 8: All existing services protected with auth and tenant middleware
- [ ] Step 9: Angular OIDC integration + branded login page
- [ ] Step 10: Security review passed, all invariants confirmed
- [ ] Step 11: Integration tests passing
