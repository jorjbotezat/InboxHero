# Squad Prompt — Implement Authentication & TenantManagementService

> **Paste this entire file as a single message to `@Squad`.**
> Squad will run the Design Review ceremony, then fan-out to the appropriate agents.

---

Team, implement the full authentication, authorization, and TenantManagementService
layer for InboxHero.

**Architecture specification:** `docs/auth-architecture.md` — all agents must read
this document before starting. It is the authoritative source.

**Detailed step-by-step reference** (for agents who need exact code guidance):
`.github/prompts/implement-auth-and-tenant-management.prompt.md`

---

## Phase 1 — Foundation (parallel)

These can all start simultaneously once the Design Review ceremony completes.

**Architect:** Validate `docs/auth-architecture.md` against architecture rules. Confirm:
- `TenantManagementService` is correctly bounded (platform users ≠ marketing contacts)
- Backend-as-Proxy for Keycloak Admin API is acceptable (external IdP, not inter-service HTTP)
- SQL Server is the correct database for `TenantManagementService`
- `ITenantContext` + `TenantMiddleware` + `TenantRoleRequirement` belong in `InboxHero.Shared`
- No existing service needs to share a database with `TenantManagementService`
Sign off or file blocking issues before Phase 2 begins.

**DevOps:** Register Keycloak and TenantManagementService in Aspire AppHost:
- Add Keycloak container (`AddKeycloak`, port 18080, `ContainerLifetime.Persistent`)
- Add SQL Server database: `ResourceNames.TenantManagementDb`
- Register `TenantManagementService` project with references to its DB and Keycloak
- Add `ResourceNames.Keycloak`, `ResourceNames.TenantManagementDb`,
  `ResourceNames.Services.TenantManagementService` to `ResourceNames.cs`
- Add `Keycloak.AuthServices.Authentication` + `Keycloak.AuthServices.Authorization`
  to `Directory.Packages.props`

**Backend:** Add shared auth primitives to `src/Shared/InboxHero.Shared/Auth/`:
- `ITenantContext` + `TenantContext` (Scoped DI)
- `TenantMiddleware` — reads `X-Tenant-Id`, validates against `memberships` JWT claim,
  auto-injects tenant if user has only one membership
- `TenantRoleRequirement` + `TenantRoleHandler`
- `MembershipClaim` record (`{ Tid, Roles[] }`)
- `AuthServiceCollectionExtensions.AddInboxHeroAuth()` — registers JWT Bearer,
  authorization policies for all roles, ITenantContext DI

---

## Phase 2 — Service Build (parallel, after Phase 1 Architect sign-off)

**Backend:** Scaffold `InboxHero.TenantManagementService`:
- Domain: `Invitation` + `TenantMembership` entities
- `TenantManagementDbContext` (SQL Server via Aspire)
- Vertical slice stubs: CreateInvitation, AcceptInvitation, RevokeInvitation,
  GetMembers, RemoveMember
- `Program.cs` wired with `AddInboxHeroAuth`, `UseTenantMiddleware`, MediatR, Scrutor
- Add to `InboxHero.sln` and `InboxHero.slnx`
Then implement invitation handlers (Keycloak Admin API via named `HttpClient`):
- `CreateInvitationHandler` — create shadow user (enabled:false), store invitation token (72h TTL)
- `AcceptInvitationHandler` — enable user, add to Keycloak Group, assign roles, consume token
- `RevokeInvitationHandler` — set `RevokedAt`

**Data:** Add EF Core migrations for `TenantManagementService`:
- `Invitations` table (unique index on Token, composite index on TenantId+InviteeEmail)
- `TenantMemberships` table (unique index on TenantId+UserId, Roles as JSON column)
- Follow the migration host pattern used in EmailTemplateService

**Backend** (ApiGateway): Configure JWT validation in the YARP ApiGateway:
- Call `AddInboxHeroAuth(config)` from `InboxHero.Shared`
- `UseAuthentication()` + `UseAuthorization()` before YARP
- Add Keycloak authority from Aspire service discovery config
- Add YARP route for `TenantManagementService`

---

## Phase 3 — Secure Existing Services (parallel, after Phase 2 Backend completes)

**Security:** Apply `AddInboxHeroAuth` + `UseTenantMiddleware` to all existing services:
CampaignService, EmailTemplateService, ContactManagementApi, SegmentationService, AnalyticsService.
Protect each endpoint with the minimum required role:
- Campaigns → `CampaignManager`
- Templates → `TemplateDesigner`
- Contacts → `ContactManager`
- Segments → `CampaignManager` or `ContactManager`
- Analytics reads → `Analyst`
- EngagementProjectionService rebuild → `PlatformAdmin` (global, not tenant-scoped)
- AnalyticsService tracking pixel + click redirect → exempt (HMAC auth, not JWT)

**Frontend:** Integrate Keycloak OIDC into the Angular 21 app and build the branded login page:

OIDC setup:
- Install `angular-auth-oidc-client`
- `AuthService` wrapping `OidcSecurityService` — exposes `isAuthenticated$`, `getAccessToken()`,
  `login()`, `logout()`, `hasRole()`, `currentTenantId()`
- `AuthGuard` (CanActivateFn)
- `authInterceptor` — injects `Authorization: Bearer {token}` and `X-Tenant-Id` header
- Routes: add `auth/callback`, `login`, `select-tenant`; wrap all existing routes with `authGuard`

Branded login page (standalone Angular Material component):
- Full-viewport background: `linear-gradient(135deg, #1f2937 0%, #0f766e 100%)`
- Centered white card, border-radius 12px, max-width 420px
- Mail envelope `mat-icon` (48px, color `#14b8a6`)
- App name "InboxHero" in `#14b8a6`, bold, large
- Tagline: "Streamline your email campaigns"
- "Sign In" button: `background #14b8a6`, hover `#0f766e`, white text, full-width, 48px height
- Footer: "© 2025 InboxHero. All rights reserved." in `rgba(255,255,255,0.5)`
- Single CTA — no username/password form; all auth delegated to Keycloak

Also create `AuthCallbackComponent` (spinner while OIDC processes, then redirect to dashboard)
and `TenantSelectorComponent` (card-based tenant picker for multi-tenant users, teal border on hover).

---

## Phase 4 — Validation (parallel, after Phase 3)

**Security:** Run security invariant audit against `docs/auth-architecture.md` Section 6:
- No cross-tenant data leaks (validate TenantMiddleware rejects wrong tenant IDs)
- EngagementProjectionService rebuild requires `PlatformAdmin`
- All services remain stateless
- Invitation tokens are random, single-use, expire at 72h
- Tracking endpoints correctly bypass JWT (HMAC only)
- Keycloak Admin credentials never logged or exposed in responses

**Testing:** Write integration and unit tests:
- `TenantMiddlewareTests` — valid/invalid/missing X-Tenant-Id scenarios
- `TenantRoleRequirementTests` — correct role grants access, wrong tenant's role denied
- `InvitationTests` (unit) — expiry, single-use, revocation
- `PlatformAdminPolicyTests` — only PlatformAdmin reaches rebuild endpoint

---

## Constraints for all agents

- Read `docs/auth-architecture.md` before starting
- Read `.squad/decisions.md` for team decisions
- `TenantManagementService` must NEVER share a database or model with `ContactManagementApi`
- All resource names from `ResourceNames.cs`, no hardcoded strings
- No Kafka publishing or consuming in `TenantManagementService`
- No audit fields (CreatedAt/LastModifiedAt/Version) unless needed for business logic
- `Invitation.CreatedAt` IS needed (invitation expiry = CreatedAt + 72h)
- Follow Vertical Slice Architecture: `Features/<Entity>/<Operation>/`
- Modern C#: records, sealed classes, pattern matching, no unnecessary comments
