# Decisions

> Team decisions that affect the whole squad. Agents read this before starting work.

## Auth & TenantManagementService (2025-03-24) — Architect

### Identity Provider: Keycloak with Single Realm

**Decision:** Use Keycloak as the external Identity Provider (IdP) for InboxHero.

Keycloak is an open-source, production-ready IdP with OIDC/OAuth 2.0 support. It is self-hosted in Docker via .NET Aspire and supports custom JWT claims required for the `memberships` claim. Configuration:
- **Single Realm:** `inboxhero`
- **Authority:** `http://localhost:18080/realms/inboxhero` (dev)
- **JWKS Endpoint:** `http://localhost:18080/realms/inboxhero/protocol/openid-connect/certs`
- **JWT `memberships` Custom Claim:** 
  ```json
  {
    "sub": "user-id-guid",
    "email": "user@example.com",
    "memberships": [
      { "tid": "tenant-guid-1", "roles": ["TenantOwner"] },
      { "tid": "tenant-guid-2", "roles": ["Analyst"] }
    ]
  }
  ```

**Roles:**
- `PlatformAdmin` — Global realm role (all tenants), checked via `realm_access.roles` claim
- Tenant-scoped roles: `TenantOwner`, `CampaignManager`, `TemplateDesigner`, `Approver`, `Developer`, `Analyst`, `ContactManager`

---

### Platform Users vs Marketing Contacts: Strict Separation

**Decision:** TenantManagementService owns platform users; ContactManagementApi owns marketing contacts. These are separate domain concepts and MUST NOT share a database or model.

- **TenantManagementService:** Manages people who operate InboxHero (platform users, invitations, memberships)
- **ContactManagementApi:** Manages email recipients (marketing contacts, segments)
- Domain models are distinct: `TenantMembership`/`Invitation` vs `Contact`
- No shared database or model
- Communication via REST API (request-driven, no Kafka between them)

---

### Backend-as-Proxy Pattern for Keycloak Admin API

**Decision:** TenantManagementService calls Keycloak Admin REST API directly for user provisioning. This is architecturally valid.

**Rationale:** Keycloak is an **external IdP**, not an InboxHero microservice. Calling external systems via HTTP is acceptable (same pattern as Stripe, SendGrid, Azure Storage SDKs). The "no HTTP between services" rule applies only to InboxHero's own services — not external systems. Backend-as-Proxy encapsulates Keycloak complexity; other services never call Keycloak directly.

---

### SQL Server for TenantManagementService

**Decision:** TenantManagementService uses SQL Server for invitation tokens and membership records.

Consistent with existing request-driven services (CampaignService, EmailTemplateService). ACID transactions required for invitation token state transitions (created → consumed → revoked). Database: `inboxhero-TenantManagementDb`, registered via Aspire AppHost.

---

### Shared Auth Primitives in InboxHero.Shared

**Decision:** All shared authentication/authorization infrastructure lives in `InboxHero.Shared/Auth/`.

Components:
- `ITenantContext` — Scoped service exposing `TenantId` and `Roles` for current request
- `TenantMiddleware` — ASP.NET Core middleware validating `X-Tenant-Id` against JWT `memberships` claim
- `TenantRoleRequirement` + `TenantRoleHandler` — Custom authorization policy handlers
- `MembershipClaim` — Record for deserializing JWT `memberships` claim
- `AuthServiceCollectionExtensions` — DI registration helper (`AddInboxHeroAuth(config)`)

All services call `AddInboxHeroAuth(config)` in `Program.cs` and consume shared infrastructure.

---

### TenantManagementService: Request-Driven Only

**Decision:** TenantManagementService does NOT publish domain events to Kafka.

Request-driven service (no downstream workflows triggered by membership changes). No other service needs to react to "User added to Tenant" events in v1. Simplifies implementation (no Outbox pattern, no Kafka consumer groups). If audit log requirements emerge, add Outbox + Kafka publishing in a future iteration.

---

### EngagementProjectionService Rebuild Endpoint Requires PlatformAdmin

**Decision:** When implementing the EngagementProjectionService rebuild endpoint, it MUST require `PlatformAdmin` role.

This is a global operation that should only be accessible to platform administrators, not tenant-scoped users. Validate this requirement in PR review.

---

### Tracking Endpoints: HMAC Auth Only, Never Add JWT

**Decision:** AnalyticsService tracking pixel and click redirect endpoints use HMAC signatures instead of JWT. Never add JWT requirement to these endpoints.

**Endpoints:**
- Open pixel: `GET /t/o/{campaignId}/{contactId}?sig=<hmac>`
- Click redirect: `GET /t/c/{linkId}?cid={campaignId}&ctid={contactId}&sig=<hmac>`

**Rationale:** Email clients cannot send JWTs (no JavaScript execution). HMAC signature prevents URL tampering (verified server-side). Single-use enforcement via database (`ON CONFLICT DO NOTHING`). No PII leakage (GUIDs only, no email addresses in URLs). Middleware exempts `/t/*` paths from JWT validation (confirmed in `TenantMiddleware.cs` line 80).

---

### PlatformAdmin: Global Realm Role, Not Tenant-Scoped

**Decision:** `PlatformAdmin` is a global realm role checked via `realm_access.roles` JWT claim, NOT via TenantRoleRequirement.

PlatformAdmin roles grant access to all tenants regardless of membership. Use `[Authorize(Policy = "RequiresPlatformAdmin")]` for platform-wide operations. Do NOT require explicit tenant membership for platform admins; they have implicit access to all tenants.
