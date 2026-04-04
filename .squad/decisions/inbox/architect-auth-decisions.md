# Architecture Decision: Authentication & Authorization Layer

**Status:** ✅ Approved  
**Date:** 2025-03-24  
**Decider:** Architect  
**Context:** Implementation of platform-wide authentication and multi-tenant authorization

---

## Decision

InboxHero will implement authentication and authorization using the following architectural decisions:

### 1. Identity Provider: Keycloak

**Decision:** Use Keycloak as the external Identity Provider (IdP) for InboxHero.

**Rationale:**
- Open-source, production-ready IdP with OIDC/OAuth 2.0 support
- Native multi-tenancy via Groups and Client Roles
- Admin REST API for user provisioning (Backend-as-Proxy pattern)
- Self-hosted in Docker via .NET Aspire (no third-party SaaS dependency)
- Supports custom JWT claims (required for `memberships` claim)

**Technology Stack:**
- Keycloak container (registered in Aspire AppHost with persistent volume)
- `Keycloak.AuthServices.Authentication` NuGet package for ASP.NET Core integration
- JWT Bearer tokens validated via JWKS endpoint

---

### 2. Multi-Tenant Authorization Model

**Decision:** Use JWT `memberships` custom claim with tenant-scoped roles.

**Claim Structure:**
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

**Rationale:**
- Single JWT encodes all tenant memberships (eliminates per-tenant token requests)
- Stateless authorization (no session storage or database lookups on every request)
- `X-Tenant-Id` header selects active tenant; middleware validates membership
- Auto-inject `X-Tenant-Id` if user has only one membership (UX optimization)

**Roles:**
- `PlatformAdmin` — Global role (all tenants)
- `TenantOwner`, `CampaignManager`, `TemplateDesigner`, `Approver`, `Developer`, `Analyst`, `ContactManager` — Tenant-scoped roles

---

### 3. Service Boundary: TenantManagementService

**Decision:** Create `TenantManagementService` as a dedicated bounded context for platform user management.

**Ownership:**
- Invitation token lifecycle (create, validate, expire, revoke)
- Platform user provisioning in Keycloak (via Admin API)
- Tenant membership records (which user belongs to which tenant with which roles)

**NOT Owned:**
- Marketing contacts (owned by `ContactManagementApi`)
- Campaign execution (owned by `CampaignService`)
- Email delivery (owned by `EmailSendingService`)

**Critical Separation:**
- `TenantManagementService` manages **platform users** (people who operate InboxHero)
- `ContactManagementApi` manages **marketing contacts** (email recipients)
- These are separate domain concepts and MUST NOT share a database or model

**Database:** SQL Server (`inboxhero-TenantManagementDb`)  
**Communication:** HTTP REST API (request-driven, no Kafka)  
**Aspire Registration:** Required in `InboxHero.AppHost/Program.cs` with resource name in `ResourceNames.cs`

---

### 4. Backend-as-Proxy Pattern for Keycloak Admin API

**Decision:** `TenantManagementService` calls Keycloak Admin REST API directly for user provisioning.

**Rationale:**
- Keycloak is an **external IdP**, not an InboxHero microservice
- Calling external systems via HTTP is acceptable (same as Stripe, SendGrid, Azure Storage SDKs)
- The "no HTTP between services" rule applies only to InboxHero's own services
- Backend-as-Proxy encapsulates Keycloak complexity; other services never call Keycloak directly

**Flow:**
1. UI calls `TenantManagementService` REST API
2. `TenantManagementService` validates business rules
3. `TenantManagementService` calls Keycloak Admin API (HTTP)
4. `TenantManagementService` stores membership record in SQL Server
5. User receives JWT from Keycloak on next login (includes new membership)

---

### 5. Database Choice: SQL Server

**Decision:** `TenantManagementService` uses SQL Server for invitation tokens and membership records.

**Rationale:**
- Consistent with existing request-driven services (`CampaignService`, `EmailTemplateService`)
- ACID transactions required for invitation token state transitions (created → consumed → revoked)
- SQL Server already registered in Aspire AppHost (reuse existing infrastructure)
- EF Core pattern already established in InboxHero (follow existing conventions)

**Database Inventory by Service:**
| Service | Database | Purpose |
|---|---|---|
| `ContactManagementApi` | Cosmos DB | Document store with change feeds |
| `SegmentationService` | Cosmos DB | Document store for segment definitions |
| `CampaignService` | SQL Server | Transactional campaign lifecycle |
| `EmailTemplateService` | SQL Server | Template metadata (HTML in Blob Storage) |
| `AnalyticsService` | PostgreSQL | Materialized views for metrics |
| `TenantManagementService` | SQL Server ✅ | Invitations + membership records |

---

### 6. Shared Auth Primitives in InboxHero.Shared

**Decision:** Place all shared authentication/authorization infrastructure in `InboxHero.Shared/Auth/`.

**Components:**
- `ITenantContext` — Scoped service exposing `TenantId` and `Roles` for current request
- `TenantMiddleware` — ASP.NET Core middleware validating `X-Tenant-Id` against JWT `memberships` claim
- `TenantRoleRequirement` + `TenantRoleHandler` — Custom authorization policy handlers
- `MembershipClaim` — Record for deserializing JWT `memberships` claim
- `AuthServiceCollectionExtensions` — DI registration helper (`AddInboxHeroAuth(config)`)

**Rationale:**
- All services need tenant context (not just TenantManagementService)
- ApiGateway needs JWT validation before YARP proxying
- Shared infrastructure prevents duplication across 7+ services

**Existing Infrastructure:**
- `ITenantContext.cs` ✅ (already exists — needs `Roles` property added)
- `TenantMiddleware.cs` ✅ (already exists — needs JWT `memberships` validation added)
- `CurrentTenantContext.cs` ✅ (implementation exists)

---

### 7. ApiGateway JWT Validation Flow

**Decision:** YARP ApiGateway validates JWT; downstream services trust forwarded identity.

**Flow:**
1. Client sends request to ApiGateway with `Authorization: Bearer <jwt>`
2. ApiGateway validates JWT signature via Keycloak JWKS endpoint
3. ApiGateway validates expiration, audience, issuer
4. ApiGateway forwards request to downstream service with claims in headers
5. Downstream service reads `X-Tenant-Id` and validates via `TenantMiddleware`

**Rationale:**
- Centralized JWT validation (single point of security enforcement)
- Downstream services remain stateless (no JWKS caching needed)
- Direct service access (e.g., gRPC) can still validate JWT independently if needed

**Configuration:**
- Keycloak Authority: `http://localhost:18080/realms/inboxhero` (dev)
- Audience: `inboxhero-api`
- JWKS endpoint: `http://localhost:18080/realms/inboxhero/protocol/openid-connect/certs`

---

### 8. No Kafka for TenantManagementService

**Decision:** `TenantManagementService` does NOT publish domain events to Kafka.

**Rationale:**
- Request-driven service (no downstream workflows triggered by membership changes)
- No other service needs to react to "User added to Tenant" events (in v1)
- Simplifies implementation (no Outbox pattern, no Kafka consumer groups)

**Future Consideration:**
- If audit log requirements emerge, add Outbox + Kafka publishing
- Alternatively: add audit log table directly in `TenantManagementService` database (simpler)

---

### 9. Tracking Endpoints Bypass JWT Auth (HMAC Only)

**Decision:** AnalyticsService tracking pixel and click redirect endpoints use HMAC signatures instead of JWT.

**Endpoints:**
- Open pixel: `GET /t/o/{campaignId}/{contactId}?sig=<hmac>`
- Click redirect: `GET /t/c/{linkId}?cid={campaignId}&ctid={contactId}&sig=<hmac>`

**Rationale:**
- Email clients cannot send JWTs (no JavaScript execution)
- HMAC signature prevents URL tampering (verified server-side)
- Single-use enforcement via database (`ON CONFLICT DO NOTHING`)
- No PII leakage (GUIDs only, no email addresses in URLs)

**Security Invariants:**
- HMAC secret stored in app configuration (never in email HTML)
- Signature includes campaign ID, contact ID, and timestamp
- Middleware exempts `/t/*` paths from JWT validation (confirmed in `TenantMiddleware.cs` line 80)

---

## Implementation Phases

### Phase 1: Infrastructure (This Branch)
- Register Keycloak in Aspire AppHost
- Add `TenantManagementService` to Aspire with SQL Server database
- Update `ResourceNames.cs` and `Program.cs`

### Phase 2: Shared Primitives
- Extend `ITenantContext` with `Roles` property
- Enhance `TenantMiddleware` to validate JWT `memberships` claim
- Add `TenantRoleRequirement` + `TenantRoleHandler`
- Create `AuthServiceCollectionExtensions.AddInboxHeroAuth()`

### Phase 3: TenantManagementService
- Scaffold service project (Vertical Slice Architecture)
- EF Core DbContext + migrations
- Features: `CreateInvitation`, `AcceptInvitation`, `RevokeInvitation`, `GetMembers`, `RemoveMember`
- Keycloak Admin API client

### Phase 4: ApiGateway Integration
- Add JWT Bearer authentication to YARP gateway
- Configure Keycloak JWKS validation
- Add route for `TenantManagementService`

### Phase 5: Service Integration
- Update all services to call `AddInboxHeroAuth(config)` in `Program.cs`
- Add `[Authorize]` attributes to endpoints
- Add tenant-scoped role requirements (`[Authorize(Policy = "RequiresCampaignManager")]`)

---

## Consequences

### Positive
- ✅ Single identity across all tenants (users don't create separate accounts per tenant)
- ✅ Stateless authorization (no database lookups on every request)
- ✅ Industry-standard security (OIDC/OAuth 2.0 via Keycloak)
- ✅ Clean service boundary (platform users separate from marketing contacts)
- ✅ Backend-as-Proxy pattern encapsulates Keycloak complexity

### Negative
- ⚠️ No audit trail for membership changes (acceptable for v1; add later if needed)
- ⚠️ JWT parsing on every request (mitigated by in-memory cache if latency issues)
- ⚠️ Keycloak Admin API rate limits (mitigated by Polly retry policy)

### Risks
- Keycloak container failure impacts all auth (mitigated by persistent volume + health checks)
- Large `memberships` claim for users in 100+ tenants (monitor token size; add claim compression if needed)

---

## References

- `docs/auth-architecture.md` — Authoritative authentication/authorization specification
- `.github/prompts/implement-auth-and-tenant-management.prompt.md` — Implementation guide
- `src/Shared/InboxHero.Shared/TenantContext/` — Existing tenant context infrastructure
- `src/Services/InboxHero.CampaignService/Program.cs` — SQL Server + EF Core reference pattern
- `src/Services/InboxHero.ContactManagementApi/Domain/ContactAggregate/Contact.cs` — Marketing contact domain model (separate from platform users)

---

**Status:** ✅ Approved to proceed. Conditions documented in `.squad/decisions/inbox/architect-auth-design-review.md`.
