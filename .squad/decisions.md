# Decisions

> Team decisions that affect the whole squad. Agents read this before starting work.

---

### 2026-04-10: Tenant Context Middleware Always in MapDefaultEndpoints()

**By:** Architecture Agent, Copilot Code-Review

**Decision:** `UseTenantContext()` middleware must be called unconditionally in `MapDefaultEndpoints()`. This applies to ALL HTTP services in InboxHero.

**Rationale:**
- All HTTP services are tenant-scoped by design
- Tenant context resolution is safe and necessary for every request
- Centralizing in `MapDefaultEndpoints()` ensures consistency across services
- Non-auth services (e.g., internal services, infra endpoints) still need tenant context

**Impact:**
- Any service calling `MapDefaultEndpoints()` automatically gets tenant context resolution
- Simplifies per-service code — no need to duplicate middleware setup
- Prevents accidental omission of tenant context

**Session:** 2026-04-10-pr36-auth-primitives-review

---

### 2026-04-10: Authentication/Authorization Middleware is Per-Service Opt-In

**By:** Copilot Code-Review, Backend Engineering Agent

**Decision:** `UseAuthentication()` and `UseAuthorization()` middleware are NOT called in `MapDefaultEndpoints()`. Each service decides independently whether to add auth middleware in its `Program.cs` before calling `MapDefaultEndpoints()`.

**Rationale:**
- Not all services require authentication (e.g., health checks, non-auth endpoints)
- Adding auth unconditionally breaks services that don't need it
- Auth is opt-in; tenant context is always-on
- Allows services to remain independent of auth requirements

**Pattern:**
```csharp
// In service Program.cs
app.UseAuthentication();      // Opt-in, if needed
app.UseAuthorization();       // Opt-in, if needed
app.MapDefaultEndpoints();    // Includes UseTenantContext()
```

**Impact:**
- Services are explicit about auth requirements
- Clearer control flow and middleware ordering
- Tenant context is decoupled from auth concerns

**Session:** 2026-04-10-pr36-auth-primitives-review

---

### 2026-04-10: TenantId Unresolved After Middleware → 403 Forbidden

**By:** George Botezat, Code-Review Agent

**Decision:** If TenantId cannot be resolved after middleware runs, return 403 Forbidden immediately. Do NOT throw an exception or default to an empty/invalid tenant.

**Rationale:**
- Prevents implicit access to `Guid.Empty` tenant (safety by default)
- Explicit rejection is clearer than exception handling
- 403 Forbidden is semantically correct (user may not have access to requested tenant)
- Faster failure than exception propagation

**Code pattern:**
```csharp
// In middleware or handler, after resolution attempt
if (context.TenantId == Guid.Empty) 
{
    httpContext.Response.StatusCode = 403;
    return;
}
```

**Impact:**
- Eliminates silent failures or implicit tenant access
- All unresolvable tenant scenarios are treated uniformly
- Cleaner error handling for clients

**Session:** 2026-04-10-pr36-auth-primitives-review

---

### 2026-04-10: PlatformAdmin Role Only From Top-Level JWT Role Claim

**By:** Code-Review Agent, Backend Engineering Agent

**Decision:** The `PlatformAdmin` role MUST only be trusted from the top-level JWT `role` claim. Do NOT trust `PlatformAdmin` from membership roles or any other claim source.

**Rationale:**
- Membership roles are user-controlled or derived from other services
- JWT role claims are cryptographically signed by the auth service
- Prevents privilege escalation via spoofed membership claims
- PlatformAdmin is a system-wide privilege and must have highest trust level

**Code pattern:**
```csharp
// ✅ Correct: Check top-level role claim
var roles = claimsPrincipal.FindAll(ClaimTypes.Role);
bool isPlatformAdmin = roles.Any(r => r.Value == "PlatformAdmin");

// ❌ Wrong: Don't extract PlatformAdmin from membership roles
var membershipRoles = claimsPrincipal.FindAll("member_roles");
// PlatformAdmin should NOT appear here
```

**Impact:**
- Eliminates privilege escalation vector
- Clearer separation between platform-wide and tenant-scoped roles
- Membership roles remain for tenant-level access control

**Session:** 2026-04-10-pr36-auth-primitives-review

---

### 2026-04-10: TryAddScoped for Idempotent DI Registration

**By:** Backend Engineering Agent

**Decision:** `AddTenantContext()` and similar middleware registration methods must use `TryAddScoped` (or `TryAddSingleton`, etc.) instead of direct `AddScoped` to ensure idempotent registration. Safe to call multiple times from different sources.

**Rationale:**
- Services may be registered from both `AddServiceDefaults()` and individual service `Program.cs`
- `TryAddScoped` silently skips if already registered (no duplicate exception)
- Prevents runtime errors and simplifies service composition
- Clear intent: "add this if not already present"

**Code pattern:**
```csharp
public static IServiceCollection AddTenantContext(this IServiceCollection services)
{
    return services.TryAddScoped<ITenantContext, TenantContext>();
}
```

**Impact:**
- Multiple calls to `AddInboxHeroAuth()` or `AddTenantContext()` are safe
- No need to coordinate DI registration across service layers
- Cleaner composition and less error-prone

**Session:** 2026-04-10-pr36-auth-primitives-review
