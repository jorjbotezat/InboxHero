# Design Review: Authentication & TenantManagementService

**Reviewer:** Architect  
**Date:** 2025-03-24  
**Branch:** `squad/auth-tenant-management-layer`  
**Spec:** `docs/auth-architecture.md`

---

## Executive Summary

This design review validates the proposed authentication, authorization, and `TenantManagementService` implementation against InboxHero's architectural principles.

**Verdict:** ✅ **APPROVED TO PROCEED** with conditions noted below.

The design is architecturally sound, maintains proper service boundaries, and follows established patterns.

---

## Validation Checklist

| # | Checkpoint | Status | Notes |
|---|---|---|---|
| 1 | **Bounded Context: Platform Users vs Marketing Contacts** | ✅ **Approved** | Clear separation confirmed. `TenantManagementService` owns platform users (people who operate InboxHero). `ContactManagementApi` owns marketing contacts (email recipients). No shared database or model. Domain models are distinct: `TenantMembership`/`Invitation` vs `Contact`. |
| 2 | **Backend-as-Proxy Pattern for Keycloak Admin API** | ✅ **Approved** | Calling Keycloak Admin REST API is valid within the "no HTTP between services" rule. Keycloak is an **external IdP**, not an InboxHero microservice. This is the same pattern as calling any third-party SaaS API (Stripe, SendGrid, etc.). The rule forbids HTTP calls between InboxHero's own services — not external systems. |
| 3 | **Database Choice: SQL Server** | ✅ **Approved** | SQL Server is correct and consistent. Both `CampaignService` and `EmailTemplateService` use SQL Server for request-driven, transactional workloads. `TenantManagementService` follows the same pattern (invitation tokens, membership records). PostgreSQL is used exclusively for AnalyticsService materialized views. Cosmos DB is for ContactManagement and Segmentation (document stores with change feeds). |
| 4 | **Shared Primitives Location: InboxHero.Shared** | ✅ **Approved** | Correct placement. `ITenantContext`, `TenantMiddleware`, `TenantRoleRequirement`, `MembershipClaim`, and `AuthServiceCollectionExtensions` belong in `InboxHero.Shared` so all services can consume them. Existing `TenantContext` infrastructure is already present (confirmed: `ITenantContext.cs`, `TenantMiddleware.cs` exist). New auth primitives extend this foundation. |
| 5 | **No Database Sharing** | ✅ **Approved** | No existing service needs modification to share a database with `TenantManagementService`. Service will get its own SQL Server database (`inboxhero-TenantManagementDb`) registered via Aspire AppHost. |
| 6 | **No Kafka** | ✅ **Approved** | `TenantManagementService` is request-driven only. Does not publish domain events (no Outbox pattern needed). Does not consume any Kafka topics. This is correct: membership changes do not trigger downstream workflows in the current design. |
| 7 | **ApiGateway JWT Validation Flow** | ✅ **Approved** | Flow is architecturally sound. YARP ApiGateway validates JWT signature/expiration using Keycloak's JWKS endpoint. Downstream services can trust forwarded identity (claims passed via headers or re-validated if directly accessed). Stateless — no session storage. |
| 8 | **EngagementProjectionService Rebuild Endpoint** | ⚠️ **Conditional** | `PlatformAdmin` requirement is correct for global operations. However, `EngagementProjectionService` is not yet implemented (listed as "📋 Planned" in Service Inventory). This endpoint does not exist in the current codebase. **Condition:** When implementing the rebuild endpoint, MUST require `PlatformAdmin` role. Document this requirement in the service's implementation ticket. |
| 9 | **Tracking Endpoints Bypass JWT Auth** | ✅ **Approved** | HMAC-based authentication for tracking pixel (`/t/o/{campaignId}/{contactId}`) and click redirect (`/t/c/{linkId}`) is architecturally acceptable. These are public endpoints called from email clients that cannot carry JWTs. HMAC signature validation prevents tampering. **Security invariants confirmed:**<br>- Tokens are time-limited (included in signature)<br>- Tokens are single-use (stored in database with `ON CONFLICT DO NOTHING`)<br>- Redirect URLs are validated before 302<br>- No PII leakage (GUIDs only, no email addresses in URLs)<br><br>**Existing implementation:** Confirmed in `TenantMiddleware.cs` line 80: tracking endpoints (`/api/t`) are excluded from tenant validation. This is correct. |

---

## Architectural Risks & Mitigation

### Risk 1: JWT Claim Parsing Performance
**Impact:** Low  
**Likelihood:** Low  

The `memberships` JWT claim is a JSON array parsed on every request by `TenantMiddleware`. For users with many tenant memberships (e.g., PlatformAdmin with access to 100+ tenants), deserialization could add latency.

**Mitigation:**
- Monitor P99 latency in TenantMiddleware (add telemetry)
- If necessary, add in-memory cache (keyed by JWT `jti` claim + `X-Tenant-Id`)
- Cache TTL = token expiry time (read from `exp` claim)

### Risk 2: Keycloak Admin API Rate Limits
**Impact:** Medium  
**Likelihood:** Low  

`TenantManagementService` calls Keycloak Admin API for user provisioning. If invitation acceptance spikes (e.g., onboarding campaign), requests could be rate-limited.

**Mitigation:**
- Use Polly retry policy with exponential backoff (already pattern in InboxHero for gRPC)
- Queue invitation acceptance requests if Keycloak returns 429 (out of scope for v1)
- Monitor Keycloak Admin API latency

### Risk 3: No Audit Trail for Membership Changes
**Impact:** Medium  
**Likelihood:** N/A (design choice)  

The current design does not publish domain events for membership changes. If future requirements need audit logs (e.g., "User X was added to Tenant Y at time Z"), there is no event stream to replay.

**Mitigation:**
- Document this as a known limitation
- If audit requirements emerge, add Outbox + Kafka publishing in a future iteration
- Alternative: Add audit log table in `TenantManagementService` database (simpler than eventing)

---

## Conditions for Approval

1. **EngagementProjectionService Rebuild Endpoint:**  
   When implementing `EngagementProjectionService`, the rebuild endpoint MUST require `PlatformAdmin` role. Add this requirement to the implementation ticket and validate in PR review.

2. **Telemetry for TenantMiddleware:**  
   Add OpenTelemetry metrics for `TenantMiddleware` execution time. Monitor P99 latency in staging before production rollout.

3. **Polly Retry Policy for Keycloak Admin API:**  
   Wrap all Keycloak Admin API HTTP calls in Polly retry policy (follow gRPC client pattern already used in InboxHero).

4. **Document Membership Audit Limitation:**  
   Add note to `docs/auth-architecture.md` Section 5 that membership changes are NOT published to Kafka in v1. If audit log requirements emerge, implement Outbox + Kafka in a future iteration.

---

## Architecture Validation: PASSED

All core architecture rules validated:

- ✅ **Service Boundaries:** Clean separation between platform users and marketing contacts
- ✅ **Communication:** External IdP calls via HTTP acceptable; no inter-service HTTP
- ✅ **Persistence:** No shared databases; SQL Server consistent with existing patterns
- ✅ **Eventing:** No Kafka usage (correct for request-driven service)
- ✅ **Infrastructure:** Aspire AppHost registration required (add to `Program.cs`, `ResourceNames.cs`)
- ✅ **Vertical Slice Architecture:** Feature folders planned (`Features/Invitations/`, `Features/Tenants/`)

---

## Next Steps

1. Architect approval recorded in `.squad/decisions/inbox/architect-auth-decisions.md`
2. DevOps Agent: Register Keycloak + TenantManagementService in Aspire AppHost
3. Backend Engineering Agent: Add shared auth primitives to `InboxHero.Shared/Auth/`
4. Backend Engineering Agent: Configure JWT validation in ApiGateway
5. Backend Engineering Agent: Scaffold `TenantManagementService` project
6. Testing Agent: Write integration tests for TenantMiddleware + auth flows

---

## Sign-off

**Architect:** Approved to proceed with conditions noted above.  
**Date:** 2025-03-24  
**Commit:** This design review will be committed to `.squad/decisions/inbox/` for team visibility.
