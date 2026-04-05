# PR #35 Backend Self-Review

**Reviewer:** Backend Engineering Agent  
**Date:** 2025-01-04  
**Branch:** squad/auth-tenant-management-layer  
**Scope:** All backend/API changes for auth and TenantManagementService

---

## ✅ Looks good

### Shared Auth Primitives
- **AuthServiceCollectionExtensions.cs** — Clean registration of JWT auth, policies, and TenantRoleHandler. All policies correctly defined per auth-architecture.md
- **InboxHeroRoles.cs** & **InboxHeroPolicies.cs** — Constants match the spec exactly. Clear separation between realm role (PlatformAdmin) and tenant-scoped roles
- **MembershipClaim.cs** — Simple record for JWT deserialization
- **TenantRoleRequirement.cs** & **TenantRoleHandler.cs** — Correct any-of semantics with case-insensitive matching
- **ITenantContext.cs** & **CurrentTenantContext.cs** — Clean abstraction for request-scoped tenant data

### TenantMiddleware
- **Comprehensive validation flow** — Correctly skips infrastructure endpoints (`/health`, `/t/*`, `/swagger`, etc.)
- **PlatformAdmin bypass** — Lines 24-30 correctly bypass membership validation for realm admins (decision: PlatformAdmin has implicit access to all tenants)
- **Auto-injection for single membership** — Lines 116-136 correctly handle missing X-Tenant-Id when user has only one tenant
- **Error responses** — Returns proper HTTP status codes (400 for bad input, 403 for access denied, 500 for internal errors) with RFC 7807 problem details
- **gRPC requests skipped** — Line 186-187 correctly bypasses middleware for gRPC calls

### TenantManagementService Domain
- **Invitation.cs** — Clean domain entity with state guards in `Accept()` and `Revoke()`. Expired/Consumed/Revoked checks are correct. 72-hour TTL enforced via `ExpiresAt`
- **TenantMembership.cs** — Static factory method validates inputs. Roles are mutable via `UpdateRoles()`

### TenantManagementService Infrastructure
- **KeycloakAdminOptions.cs** & **TenantManagementOptions.cs** — Proper IOptions pattern with `[Required]` validation and `SectionName` constants
- **KeycloakAdminTokenHandler.cs** — Excellent token caching with 30-second expiry buffer, double-checked locking, and proper semaphore disposal. Uses separate HTTP client for token endpoint (no circular auth dependency)
- **TenantManagementDbContext.cs** — Clean EF Core configuration with JSON column conversion for roles array, unique indexes on `(TenantId, UserId)` and `Token`
- **InitialCreate migration** — Schema matches domain entities exactly

### TenantManagementService Handlers
- **CreateInvitationCommand.cs** — Generates cryptographically secure 32-byte token, creates shadow user if needed, stores invitation with 72h expiry
- **AcceptInvitationCommand.cs** — Validates invitation state via domain method, enables user in Keycloak, adds to group, upserts membership record
- **RevokeInvitationCommand.cs** — Uses domain `Revoke()` method, validates tenant ownership
- **RemoveMemberCommand.cs** — Removes from Keycloak group and deletes membership record
- **GetMembersQuery.cs** — Clean read-only query with projection to DTO

### TenantManagementService Endpoints
- **CreateInvitationEndpoint.cs** — Validates route `tenantId` matches `ITenantContext.TenantId` (line 27-30), requires TenantOwner policy
- **AcceptInvitationEndpoint.cs** — Correctly marked `AllowAnonymous()` (invitee not yet authenticated)
- **RevokeInvitationEndpoint.cs** — Validates route `tenantId` matches context (line 27-30)
- **RemoveMemberEndpoint.cs** — Validates route `tenantId` matches context (line 27-30)
- **GetMembersEndpoint.cs** — Protected by `RequiresTenantOwner` policy

### TenantManagementService Program.cs
- **IOptions validation** — Lines 6-16 use `ValidateDataAnnotations()` + `ValidateOnStart()` for both KeycloakAdmin and TenantManagement options
- **Token handler registration** — Line 22 correctly registers as Singleton (stateful caching)
- **Keycloak Admin client** — Lines 25-30 configure BaseAddress and inject token handler
- **Middleware ordering** — Lines 56-57: Authentication → Authorization (TenantMiddleware not added — see blocking issue below)
- **Development migration** — Lines 66-79 correctly run `MigrateAsync()` for SQL Server

### ApiGateway
- **YARP configuration** — Lines 54-64 in appsettings.json correctly route `/api/tenant-management/**` to TenantManagementService with path strip transform
- **Middleware ordering** — Lines 48-49 in Program.cs: Authentication → Authorization before YARP
- **CORS + PNA** — Lines 12-20 + 34-42 correctly handle CORS and Chrome Private Network Access preflight

### Existing Services Secured
- **CampaignService** — Lines 72 & 85-86 in Program.cs: `AddInboxHeroAuth()` registered, middleware correctly ordered
- **CreateCampaignEndpoint.cs** — Line 10: Requires `RequiresCampaignManagerOrTenantOwner` policy, line 27 reads `tenantContext.TenantId`
- **ScheduleCampaignEndpoint.cs** — Line 10: Requires `RequiresCampaignManagerOrTenantOwner`, line 27 passes `tenantContext.TenantId` to command
- **AnalyticsService** — Lines 8 & 75-76 in Program.cs: Auth middleware correctly ordered
- **GetCampaignSummaryEndpoint.cs** — Line 12: Requires `RequiresAnalystOrTenantOwner`, line 26 validates against `tenantContext.TenantId`
- **TrackOpenEndpoint.cs** — Line 23: Correctly marked `AllowAnonymous()` (email clients can't send JWTs, HMAC-only auth)

### Tests
- **TenantMiddlewareTests.cs** — 11 test cases covering: valid tenant, missing membership, auto-injection, multiple memberships, invalid formats, empty GUID, anonymous endpoints, health endpoints, tracking endpoints. All assertions correct
- **TenantRoleHandlerTests.cs** — 6 test cases covering: required role, missing role, case-insensitive matching, wrong role, empty roles, multiple roles. All assertions correct
- **PlatformAdminPolicyTests.cs** — 5 test cases covering: realm role authorized, tenant-only unauthorized, unauthenticated, both roles, exact match. All assertions correct
- **InvitationTests.cs** — 10 test cases covering: fresh invitation, expired, consumed, revoked, boundary conditions, 72-hour TTL. All assertions correct

### Aspire
- **AppHost Program.cs** — Lines 10 & 212-220: TenantManagementService correctly registered with SQL Server database, Keycloak reference, and environment variable for admin URL
- **ResourceNames.cs** — Line 19: `TenantManagementDb` constant added, line 55: Service name constant added

---

## 🔴 Blocking issues (must fix)

### 1. TenantMiddleware not registered in any service

**Files affected:** All services  
**Problem:** `TenantMiddleware` is implemented in `InboxHero.Shared` and has extension methods (`AddTenantContext()` + `UseTenantContext()`) but **no service calls them**.

**Impact:** The middleware that validates `X-Tenant-Id` against JWT `memberships` claim and populates `ITenantContext` **never runs**. Authorization policies requiring tenant-scoped roles will fail because `ITenantContext.Roles` is always empty.

**Evidence:**
- Searched all services for `AddTenantContext`, `UseTenantContext`, `TenantMiddleware` — **zero matches**
- `TenantMiddleware.InvokeAsync` is never invoked in the pipeline
- `CurrentTenantContext` is registered but never populated

**Required fix:**
Every service must call:
```csharp
// In Program.cs after AddInboxHeroAuth()
builder.Services.AddTenantContext();

// In middleware pipeline after UseAuthorization()
app.UseAuthentication();
app.UseAuthorization();
app.UseTenantContext();  // ← Missing everywhere
```

**Files to fix:**
- `src/Services/InboxHero.CampaignService/Program.cs`
- `src/Services/InboxHero.AnalyticsService/Program.cs`
- `src/Services/InboxHero.TenantManagementService/Program.cs`
- `src/Services/InboxHero.ApiGateway/Program.cs`
- `src/Services/InboxHero.ContactManagementApi/Program.cs`
- `src/Services/InboxHero.SegmentationService/Program.cs`
- `src/Services/InboxHero.EmailTemplateService/Program.cs`

**Alternative fix:** Embed `AddTenantContext()` and `UseTenantContext()` inside `AddInboxHeroAuth()` and create a `UseInboxHeroAuth()` extension method so services don't forget to wire it up.

---

### 2. RemoveMember uses TenantId instead of Keycloak group ID

**File:** `src/Services/InboxHero.TenantManagementService/Features/Tenants/RemoveMember/RemoveMemberCommand.cs`  
**Line:** 24  

**Problem:**
```csharp
var removeResponse = await adminClient.DeleteAsync(
    $"/admin/realms/{realm}/users/{request.UserId}/groups/{request.TenantId}", ct);
```

The Keycloak Admin API expects the **Keycloak internal group ID** (a different GUID), not the tenant GUID that we use as the group name. This works in `AcceptInvitationCommand` because it first resolves the group ID (lines 42-52), but `RemoveMemberCommand` skips that step.

**Expected behavior:** Should resolve Keycloak group ID by searching for the group with `name = tenantId.ToString()` (same pattern as `AcceptInvitationCommand.cs` lines 42-49).

**Impact:** `DELETE` call will fail with 404 Not Found because `{request.TenantId}` is not a valid Keycloak group ID.

**Required fix:**
```csharp
// Add after line 18 (before the DELETE call):
logger.LogInformation("Resolving Keycloak group for tenant {TenantId}", request.TenantId);
var groupsResponse = await adminClient.GetAsync(
    $"/admin/realms/{realm}/groups?search={request.TenantId}&exact=true", ct);
groupsResponse.EnsureSuccessStatusCode();
var groups = await groupsResponse.Content.ReadFromJsonAsync<System.Text.Json.JsonElement[]>(ct) ?? [];

if (groups.Length == 0)
    throw new NotFoundException($"Tenant group {request.TenantId} not found in Keycloak");

var group = groups[0];
var groupId = group.GetProperty("id").GetString()!;

// Then use groupId in DELETE:
var removeResponse = await adminClient.DeleteAsync(
    $"/admin/realms/{realm}/users/{request.UserId}/groups/{groupId}", ct);
```

---

### 3. GetMembers endpoint does not validate route tenantId against ITenantContext

**File:** `src/Services/InboxHero.TenantManagementService/Features/Tenants/GetMembers/GetMembersEndpoint.cs`  
**Lines:** 18-26  

**Problem:** Unlike `CreateInvitation`, `RevokeInvitation`, and `RemoveMember` endpoints, `GetMembers` does not validate that the route `tenantId` parameter matches `ITenantContext.TenantId`.

**Impact:** A user with `TenantOwner` role in Tenant A could send:
```
GET /tenants/{tenantB-guid}/members
Headers: X-Tenant-Id: {tenantA-guid}
```
They pass the `RequiresTenantOwner` policy check (because they are TenantOwner in Tenant A), but the query retrieves members of Tenant B.

**Required fix:**
```csharp
private static async Task<IResult> HandleAsync(
    Guid tenantId,
    ISender sender,
    ITenantContext tenantContext,  // ← Add parameter
    CancellationToken ct)
{
    // Validate route tenantId matches active tenant context
    if (tenantId != tenantContext.TenantId)
    {
        return TypedResults.Forbid();
    }

    var query = new GetMembersQuery(tenantId);
    var members = await sender.Send(query, ct);
    return TypedResults.Ok(members);
}
```

And update the endpoint mapping to inject `ITenantContext`:
```csharp
app.MapGet("/tenants/{tenantId:guid}/members",
    async (Guid tenantId, ISender sender, ITenantContext tenantContext, CancellationToken ct) =>
        await HandleAsync(tenantId, sender, tenantContext, ct))
```

---

### 4. PlatformAdmin bypass in TenantMiddleware does not populate ITenantContext

**File:** `src/Shared/InboxHero.Shared/TenantContext/TenantMiddleware.cs`  
**Lines:** 24-30  

**Problem:** When a PlatformAdmin user makes a request, the middleware bypasses all validation and calls `_next(context)` without populating `tenantContext.TenantId` or `tenantContext.Roles`.

**Impact:** Endpoints that depend on `ITenantContext.TenantId` (e.g., `CreateCampaignEndpoint` line 27 reads `tenantContext.TenantId`) will get `Guid.Empty` for PlatformAdmin users. This breaks the implicit access guarantee from the decision doc: "PlatformAdmin roles grant access to all tenants regardless of membership. Do NOT require explicit tenant membership for platform admins; they have implicit access to all tenants."

**Decision reference:** `.squad/decisions.md` lines 104-108

**Expected behavior:** PlatformAdmin users should still have `ITenantContext.TenantId` populated from the `X-Tenant-Id` header (or reject the request if missing). The bypass only skips **membership validation**, not tenant ID resolution.

**Required fix:**
```csharp
// PlatformAdmin bypasses membership requirement but still needs tenant ID
if (context.User.IsInRole("PlatformAdmin"))
{
    // Still resolve tenant ID from header
    if (!context.Request.Headers.TryGetValue(TenantIdHeader, out StringValues headerValue) ||
        !Guid.TryParse(headerValue.ToString(), out var tenantId) || tenantId == Guid.Empty)
    {
        _logger.LogWarning("PlatformAdmin user {UserId} missing valid {HeaderName} header",
            context.User.Identity!.Name, TenantIdHeader);
        await WriteBadRequestAsync(context, $"Missing or invalid {TenantIdHeader} header");
        return;
    }

    tenantContext.SetTenantId(tenantId);
    tenantContext.SetRoles(new[] { InboxHeroRoles.PlatformAdmin });  // Or empty array, depends on policy needs

    _logger.LogDebug("PlatformAdmin user {UserId} granted implicit access to tenant {TenantId}",
        context.User.Identity!.Name, tenantId);
    await _next(context);
    return;
}
```

---

## ⚠️ Minor issues (should fix before merge)

### 1. Missing test for PlatformAdmin bypass in TenantMiddleware

**File:** `tests/InboxHero.Shared.Tests/Auth/TenantMiddlewareTests.cs`  

**Issue:** No test case verifies that a user with the `PlatformAdmin` realm role bypasses membership validation.

**Suggested test:**
```csharp
[Fact]
public async Task InvokeAsync_PlatformAdmin_BypassesMembershipValidation()
{
    // Arrange
    var tenantId = Guid.NewGuid();
    var context = CreateContext(
        isAuthenticated: true,
        tenantIdHeader: tenantId.ToString(),
        memberships: null,  // No memberships claim
        isPlatformAdmin: true);
    var tenantContext = new CurrentTenantContext();
    var middleware = new TenantMiddleware(_next, _logger);

    // Act
    await middleware.InvokeAsync(context, tenantContext);

    // Assert
    await _next.Received(1).Invoke(context);
    tenantContext.TenantId.Should().Be(tenantId);  // After fixing blocking issue #4
    context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
}
```

Update `CreateContext` to accept `isPlatformAdmin` parameter and add `ClaimTypes.Role` claim.

---

### 2. Invitation token not validated for uniqueness before insert

**File:** `src/Services/InboxHero.TenantManagementService/Features/Invitations/CreateInvitation/CreateInvitationCommand.cs`  
**Lines:** 37-51  

**Issue:** The handler generates a 32-byte secure random token and inserts it into the database. While the database has a unique constraint on `Token` (line 32 in `TenantManagementDbContext.cs`), the handler does not catch `DbUpdateException` for duplicate token violations.

**Impact:** Extremely low probability (2^-256), but if a collision occurs, the insert will fail and return a 500 Internal Server Error instead of retrying with a new token.

**Suggested fix:** Wrap insert in a retry loop (max 3 attempts) with collision detection, or catch `DbUpdateException` and check for unique constraint violation.

---

### 3. CreateInvitation does not check for existing pending invitations

**File:** `src/Services/InboxHero.TenantManagementService/Features/Invitations/CreateInvitation/CreateInvitationCommand.cs`  

**Issue:** A TenantOwner can create multiple pending invitations for the same email address. This could lead to confusion if the invitee accepts an older invitation after a newer one was sent.

**Suggested behavior:** Before creating a new invitation, check if a non-expired, non-consumed, non-revoked invitation exists for the same `(TenantId, InviteeEmail)` pair. Either:
- Return the existing invitation URL, or
- Auto-revoke the old invitation and create a new one

**Index exists:** Line 33 in `TenantManagementDbContext.cs` has an index on `(TenantId, InviteeEmail)` — query will be fast.

---

### 4. AcceptInvitation does not validate Keycloak user email matches invitation email

**File:** `src/Services/InboxHero.TenantManagementService/Features/Invitations/AcceptInvitation/AcceptInvitationCommand.cs`  
**Lines:** 22-32  

**Issue:** The handler searches Keycloak for a user by email (`invitation.InviteeEmail`) but does not verify that the user who actually accepted the invitation (identified by the JWT `sub` claim after redirect) matches the invited email.

**Scenario:** Alice invites `bob@example.com`. Charlie (authenticated as `charlie@example.com`) gets the invitation token URL and calls the accept endpoint. If Bob's shadow user was already created, Charlie will be added to Bob's tenant membership.

**Suggested fix:** After line 32, verify:
```csharp
var authenticatedUserId = httpContext.User.FindFirst("sub")?.Value;
if (authenticatedUserId != userId)
{
    logger.LogWarning("User {AuthUserId} attempted to accept invitation for {InviteeEmail}",
        authenticatedUserId, invitation.InviteeEmail);
    throw new BadRequestException("This invitation was sent to a different email address");
}
```

Requires injecting `IHttpContextAccessor` or passing `HttpContext` to the handler.

---

### 5. KeycloakAdminTokenHandler logs client secret at Information level

**File:** `src/Services/InboxHero.TenantManagementService/Infrastructure/KeycloakAdminTokenHandler.cs`  
**Line:** 78  

**Issue:**
```csharp
_logger.LogInformation("Keycloak admin token fetched successfully. ExpiresIn={ExpiresIn}s", expiresIn);
```

While this line itself doesn't log the secret, the earlier POST request (lines 59-67) includes the client secret in the form body. If detailed HTTP logging is enabled (e.g., via `HttpLoggingMiddleware`), the secret could appear in logs.

**Suggested fix:** Add a comment warning against enabling detailed HTTP logging for the `keycloak-token` client, or configure `HttpLoggingOptions` to exclude the token client.

---

### 6. TenantManagement appsettings.json has placeholder secret

**File:** `src/Services/InboxHero.TenantManagementService/appsettings.json`  
**Line:** 19  

**Issue:**
```json
"Secret": "__set-via-environment__"
```

This is fine for development but should be documented somewhere (e.g., README or `docs/local-setup.md`) explaining that developers must set the `KeycloakAdmin__Credentials__Secret` environment variable or use User Secrets.

**Impact:** Developers running the service locally will get `ValidateOnStart()` failure (empty string fails `[Required]`) unless they know to set the environment variable.

**Suggested fix:** Add a comment in the file or update the Aspire AppHost to inject the secret via `.WithEnvironment()`.

---

### 7. GetMembers query does not filter by tenant context

**File:** `src/Services/InboxHero.TenantManagementService/Features/Tenants/GetMembers/GetMembersQuery.cs`  
**Line:** 19  

**Issue:** The query filters by `request.TenantId` (from the route parameter), but after fixing blocking issue #3 (adding tenant context validation in the endpoint), the query should filter by `tenantContext.TenantId` instead to guarantee alignment.

**Suggested fix:** Change the query to accept `ITenantContext` and use `tenantContext.TenantId`:
```csharp
public sealed record GetMembersQuery(Guid TenantId) : IRequest<IReadOnlyList<TenantMemberResponse>>;

public sealed class GetMembersHandler(
    TenantManagementDbContext db,
    ILogger<GetMembersHandler> logger) : IRequestHandler<GetMembersQuery, IReadOnlyList<TenantMemberResponse>>
{
    public async Task<IReadOnlyList<TenantMemberResponse>> Handle(GetMembersQuery request, CancellationToken ct)
    {
        var memberships = await db.TenantMemberships
            .Where(m => m.TenantId == request.TenantId)  // ← Already correct, just needs endpoint fix
            .Select(m => new TenantMemberResponse(
                m.Id,
                m.TenantId,
                m.UserId,
                m.UserEmail,
                m.Roles))
            .ToListAsync(ct);

        logger.LogInformation("Retrieved {Count} members for tenant {TenantId}",
            memberships.Count, request.TenantId);

        return memberships;
    }
}
```

This is already correct in the handler — the endpoint just needs to enforce the validation.

---

## 💡 Suggestions (optional improvements)

### 1. Extract Keycloak group resolution into a shared helper

**Files affected:** `AcceptInvitationCommand.cs`, `RemoveMemberCommand.cs` (after fixing blocking issue #2)

**Observation:** Lines 42-52 in `AcceptInvitationCommand.cs` and the proposed fix for `RemoveMemberCommand.cs` both resolve a Keycloak group ID from a tenant GUID. This logic is duplicated.

**Suggestion:** Create a helper method:
```csharp
// In Infrastructure/KeycloakHelpers.cs or as an extension method
public static async Task<string> ResolveGroupIdAsync(
    this HttpClient adminClient,
    string realm,
    Guid tenantId,
    CancellationToken ct)
{
    var groupsResponse = await adminClient.GetAsync(
        $"/admin/realms/{realm}/groups?search={tenantId}&exact=true", ct);
    groupsResponse.EnsureSuccessStatusCode();
    var groups = await groupsResponse.Content.ReadFromJsonAsync<JsonElement[]>(ct) ?? [];
    
    if (groups.Length == 0)
        throw new NotFoundException($"Tenant group {tenantId} not found in Keycloak");

    return groups[0].GetProperty("id").GetString()!;
}
```

Use in both handlers to reduce duplication.

---

### 2. Add email sending to CreateInvitation

**File:** `src/Services/InboxHero.TenantManagementService/Features/Invitations/CreateInvitation/CreateInvitationCommand.cs`  

**Observation:** The handler generates an invitation URL but does not send an email. The inviter must manually copy/paste the URL to the invitee.

**Suggestion:** Integrate with `EmailSendingService` (or a simple SMTP client) to send a transactional "You've been invited" email with the invitation link. This would require:
- Adding an email template (MJML or plain HTML)
- Calling SMTP or enqueuing a message to a `user-invitations` Kafka topic
- Handling email delivery failures (log + return URL anyway)

This is out of scope for the auth layer MVP but would improve UX.

---

### 3. Add audit logging for invitation lifecycle

**File:** `src/Services/InboxHero.TenantManagementService`  

**Observation:** The decision doc (line 79-80) notes: "If audit log requirements emerge, add Outbox + Kafka publishing in a future iteration."

**Suggestion:** Even without Kafka, add structured logging for security-relevant events:
- Invitation created: `InviterId`, `TenantId`, `InviteeEmail`, `Roles`
- Invitation accepted: `UserId`, `TenantId`, `InvitationId`
- Invitation revoked: `RevokerId`, `TenantId`, `InvitationId`
- Member removed: `RemoverId`, `TenantId`, `UserId`

This would make it easier to investigate suspicious activity (e.g., unauthorized role grants).

---

### 4. Add rate limiting for AcceptInvitation endpoint

**File:** `src/Services/InboxHero.TenantManagementService/Features/Invitations/AcceptInvitation/AcceptInvitationEndpoint.cs`  

**Observation:** The endpoint is marked `AllowAnonymous()` and validates tokens. An attacker could brute-force valid tokens by trying many GUIDs.

**Mitigation:** The 32-byte token has 2^256 possible values, making brute-force infeasible. However, adding rate limiting (e.g., 10 attempts per IP per minute) would provide defense-in-depth.

**Suggestion:** Use `AspNetCoreRateLimit` NuGet package or middleware to throttle this endpoint.

---

### 5. Consider using Keycloak Events for membership sync

**Observation:** The current implementation manually syncs `TenantMemberships` table with Keycloak group assignments. If a PlatformAdmin directly modifies group membership in the Keycloak Admin Console, the `TenantMemberships` table will be out of sync.

**Suggestion:** Enable Keycloak Event Listeners (webhook or Kafka) to publish `USER_ADDED_TO_GROUP` / `USER_REMOVED_FROM_GROUP` events. TenantManagementService could consume these events and update the database. This is a v2 feature.

---

### 6. Add JSON source generation for TenantManagementService

**File:** `src/Services/InboxHero.TenantManagementService/Program.cs`  

**Observation:** Other services register `JsonSerializerContext` for AOT-compatible JSON serialization (see `CampaignService/Program.cs` lines 6-9). TenantManagementService does not.

**Suggestion:** Create `TenantManagementServiceJsonContext.cs` and register serializable types (`InvitationUrlResponse`, `TenantMemberResponse`, `AcceptInvitationRequest`, `CreateInvitationRequest`). This improves startup time and enables trimming for native AOT.

---

### 7. Use typed HTTP client for Keycloak Admin API

**Observation:** `AcceptInvitationCommand.cs` and `CreateInvitationCommand.cs` use `IHttpClientFactory.CreateClient("keycloak-admin")` and build URLs manually with string interpolation.

**Suggestion:** Use Refit or create a typed client with methods like:
```csharp
public interface IKeycloakAdminClient
{
    Task<KeycloakUser[]> GetUsersByEmailAsync(string email, CancellationToken ct);
    Task EnableUserAsync(string userId, CancellationToken ct);
    Task AddUserToGroupAsync(string userId, string groupId, CancellationToken ct);
    Task RemoveUserFromGroupAsync(string userId, string groupId, CancellationToken ct);
}
```

This would improve testability (mock the interface) and reduce URL construction errors.

---

## Summary

### Blocking Issues: 4
1. **TenantMiddleware not registered** — Breaks all tenant-scoped authorization
2. **RemoveMember uses wrong group ID** — Keycloak API call will fail
3. **GetMembers missing tenant validation** — Cross-tenant data leak
4. **PlatformAdmin bypass doesn't populate TenantId** — Breaks implicit access guarantee

### Minor Issues: 7
1. Missing test for PlatformAdmin bypass
2. Invitation token not validated for uniqueness
3. CreateInvitation allows duplicate pending invitations
4. AcceptInvitation doesn't validate user email match
5. KeycloakAdminTokenHandler logging could expose secrets
6. TenantManagement appsettings.json placeholder needs documentation
7. GetMembers query alignment (cosmetic after endpoint fix)

### Suggestions: 7
1. Extract Keycloak group resolution helper
2. Add email sending to CreateInvitation
3. Add audit logging for invitation lifecycle
4. Add rate limiting for AcceptInvitation
5. Consider Keycloak Events for membership sync
6. Add JSON source generation
7. Use typed HTTP client for Keycloak Admin API

---

## Recommendation

**Do not merge** until all 4 blocking issues are resolved. The minor issues should ideally be addressed but are not merge-blockers. The suggestions can be deferred to future PRs.

---

**Next Steps:**
1. Fix blocking issue #1: Add `AddTenantContext()` + `UseTenantContext()` to all services
2. Fix blocking issue #2: Resolve Keycloak group ID in `RemoveMemberCommand`
3. Fix blocking issue #3: Add tenant validation to `GetMembersEndpoint`
4. Fix blocking issue #4: Populate `TenantId` for PlatformAdmin in `TenantMiddleware`
5. Re-run all tests to verify fixes
6. Address minor issues (recommend fixing #3 and #4 for security)
7. Request review from Architecture Agent for cross-service implications
