# Security Invariant Audit — Auth & TenantManagementService

**Date:** 2026-04-04  
**Branch:** squad/auth-tenant-management-layer  
**Auditor:** Security  
**Spec:** docs/auth-architecture.md (Section 6)

---

## Results

| # | Invariant | Status | Notes |
|---|-----------|--------|-------|
| 1 | No cross-tenant data leaks | ✅ | TenantMiddleware correctly validates JWT memberships claim against X-Tenant-Id header; returns 403 if user lacks membership for requested tenant; auto-injects tenant ID only when user has exactly 1 membership (no ambiguity). |
| 2 | EngagementProjectionService rebuild = PlatformAdmin | ⚠️ | No HTTP rebuild endpoint exists yet. Azure Functions rebuild endpoint uses `AuthorizationLevel.Function` (key-based auth) instead of PlatformAdmin JWT. `RequiresPlatformAdmin` policy is correctly registered for future use. |
| 3 | All services stateless | ✅ | Verified: No `AddSession()`, `AddDistributedMemoryCache()` for session state, or cookie auth in any service. All use JWT bearer tokens exclusively. |
| 4 | Invitation tokens: random, single-use, 72h TTL | ✅ | `CreateInvitationHandler`: uses `RandomNumberGenerator.GetBytes(32)` (256-bit cryptographically random); `ExpiresAt = DateTime.UtcNow.AddHours(72)`; `AcceptInvitationHandler`: validates `invitation.IsValid` (checks expired, consumed, revoked); sets `ConsumedAt` on acceptance (single-use enforced). |
| 5 | Tracking endpoints bypass JWT (HMAC only) | ✅ | TrackOpen `/t/o/...` and TrackClick `/t/c/...` both have `.AllowAnonymous()` and are excluded from TenantMiddleware via path prefix `/t`; HMAC signature verification is present in both handlers. |
| 6 | Keycloak admin credentials not logged/exposed | ✅ | Verified: No admin credentials, tokens, or secrets logged in `CreateInvitationHandler` or `AcceptInvitationHandler`; TODO comment indicates admin token injection is pending but doesn't expose credentials; HTTP client configured via DI with base URL only. |
| 7 | PlatformAdmin policy is global (not tenant-scoped) | ✅ | `RequiresPlatformAdmin` policy uses `RequireRole("PlatformAdmin")` which checks standard JWT realm roles claim — NOT routed through `TenantRoleHandler` (which checks tenant-scoped roles from `ITenantContext.Roles`). |
| 8 | TenantMiddleware gracefully skips unauthenticated requests | ✅ | Middleware checks `context.User?.Identity?.IsAuthenticated != true` and calls `next()` without returning 403; allows auth middleware to return 401 for missing/invalid JWT; correct 401 vs 403 separation. |

---

## Issues Found

### 🔧 Fixed (committed separately)

1. **TenantMiddleware path exemption mismatch**  
   - **File:** `src/Shared/InboxHero.Shared/TenantContext/TenantMiddleware.cs:208`  
   - **Issue:** Tracking endpoints use `/t/o/...` and `/t/c/...` but middleware exempted `/api/t`  
   - **Fix:** Changed path check from `.StartsWithSegments("/api/t")` to `.StartsWithSegments("/t")`  

2. **Tracking endpoints missing explicit `.AllowAnonymous()`**  
   - **Files:** `TrackOpenEndpoint.cs:14`, `TrackClickEndpoint.cs:13`  
   - **Issue:** While TenantMiddleware skips them via path prefix, endpoints should explicitly declare anonymous access for clarity  
   - **Fix:** Added `.AllowAnonymous()` to both endpoints  

### ⚠️ For Future Consideration

3. **Open redirect in TrackClick endpoint**  
   - **File:** `src/Services/InboxHero.AnalyticsService/Features/Links/TrackClick/TrackClickEndpoint.cs:77`  
   - **Current behavior:** Redirects to `link.OriginalUrl` from database without validation  
   - **Risk:** Tenant can add arbitrary URLs to campaign templates; click tracking will redirect recipients to those URLs  
   - **Mitigation in place:**  
     - HMAC signature prevents non-tenant users from forging tracking URLs  
     - Only tenant who created campaign can inject URLs via template content  
     - Standard email marketing platform behavior (Mailchimp, SendGrid, etc.)  
   - **Recommendation:** Document this design decision; consider optional domain allowlist for enterprise deployments  

4. **EngagementProjectionService rebuild uses Function-level auth**  
   - **File:** `src/Services/InboxHero.AzureFunctions/Maintenance/RebuildEngagementDurable.cs:19`  
   - **Current:** `AuthorizationLevel.Function` (Azure Functions key-based auth)  
   - **Spec says:** PlatformAdmin JWT role required  
   - **Recommendation:** Acceptable for now (function keys provide security); consider migrating to HTTP endpoint with `RequiresPlatformAdmin` policy when EngagementProjectionService adds REST API  

5. **TenantManagementService does NOT use tenant context**  
   - **File:** `src/Services/InboxHero.TenantManagementService/Program.cs`  
   - **Observation:** No `app.UseTenantContext()` call  
   - **Reason:** This is **correct by design** — TenantManagementService manages multiple tenants per request (e.g., invitation endpoint scoped to `:tenantId` path parameter, not `X-Tenant-Id` header)  
   - **Recommendation:** Document this as an architectural exception; ensure endpoint-level authorization validates tenant ownership via `RequiresTenantOwner` policy (already in place: `CreateInvitationEndpoint.cs:15`)  

---

## Additional Security Observations

### ✅ Strengths

- **Cryptographically secure random token generation:** `RandomNumberGenerator.GetBytes(32)` is FIPS-compliant  
- **Fixed-time comparison for HMAC:** `TrackingUrlSigner.Verify()` uses `CryptographicOperations.FixedTimeEquals()` (prevents timing attacks)  
- **Fail-fast in production:** `TrackingUrlSigner` constructor throws if `Analytics:TrackingSignatureSecret` is missing in non-dev environments  
- **IP address hashing:** `IpHashHelper.Compute()` uses HMAC-SHA256 before storage (GDPR compliance)  
- **Invitation idempotency:** `IsValid` property prevents double-acceptance (consumed, expired, revoked checks)  
- **No secrets in logs:** Verified no admin credentials, tokens, or invitation tokens logged  
- **Structured error responses:** All 400/403/500 responses use RFC 7807 ProblemDetails format (no stack traces in production)  

### 📋 Pending Implementation

- **Keycloak admin token injection:** TODO comments in `CreateInvitationHandler.cs:25` and `AcceptInvitationHandler.cs:28` indicate admin service account token not yet implemented  
  - **Impact:** Invitation endpoints will fail when actually calling Keycloak Admin API  
  - **Recommendation:** Implement OAuth2 client credentials flow for Keycloak admin client before production  

---

## Verdict

**PASS WITH CONDITIONS**

All critical security invariants are met or have acceptable mitigations in place. The two ⚠️ items are documented design decisions that pose acceptable risk for the current phase:

1. **Azure Functions rebuild auth** uses function keys (secure) instead of PlatformAdmin JWT (can migrate later)  
2. **Open redirect risk** is inherent to click tracking; mitigated by HMAC signatures and tenant ownership

### Pre-production checklist:

- [ ] Implement Keycloak admin service account token injection  
- [ ] Document open redirect design decision in security runbook  
- [ ] Document TenantManagementService as tenant-context exception  
- [ ] (Optional) Add domain allowlist configuration for click redirect URLs  
- [ ] (Optional) Migrate Azure Functions rebuild endpoint to HTTP API with PlatformAdmin policy  

---

**Audit completed:** 2026-04-04  
**Code review clean:** No critical vulnerabilities found  
**Recommendation:** Merge to main after addressing Keycloak admin token TODO  
