---
name: inboxhero-security
description: >-
  Enforces InboxHero security controls across authentication, authorization, multi-tenant
  isolation, tracking URL HMAC verification, data privacy, GitHub Actions supply-chain
  pinning (`S7637`), and local SonarQube secrets scanning. Use when implementing or
  reviewing endpoints, middleware, Cosmos queries, tracking endpoints, CI workflows, or
  handling credentials.
---

# InboxHero Security & Multi-Tenant Standards

Apply these controls whenever building or reviewing endpoints, persistence layers, tracking URLs, or CI workflows across InboxHero.

## 1. Keycloak Authentication & RBAC

Authentication and authorization are configured centrally via `builder.Services.AddInboxHeroAuth(builder.Configuration, builder.Environment)` (`src/Shared/InboxHero.Shared/Auth/`).

- **Roles (`InboxHeroRoles`)**:
  - Global Keycloak realm role: `PlatformAdmin`
  - Tenant-scoped roles (from Keycloak `groups` claims parsed by `TenantGroupRoleParser`): `TenantOwner`, `CampaignManager`, `TemplateDesigner`, `ContactManager`, `Analyst`
- **Endpoint Policies (`InboxHeroPolicies`)**: Every protected Minimal API endpoint must call `.RequireAuthorization(InboxHeroPolicies.<Policy>)`:
  - `RequiresPlatformAdmin`
  - `RequiresTenantOwner`
  - `RequiresCampaignManagerOrTenantOwner`
  - `RequiresTemplateDesigner`
  - `RequiresTemplateReader`
  - `RequiresAnalystOrTenantOwner`
  - `RequiresContactManager`
- `TenantRoleHandler` enforces that the authenticated user holds the required role **for the resolved `ITenantContext.TenantId`** (never trust a role from a different tenant).

---

## 2. Multi-Tenant Isolation (`TenantMiddleware` & `ITenantContext`)

- **`TenantMiddleware`** (`src/Shared/InboxHero.Shared/TenantContext/TenantMiddleware.cs`):
  - Requires an authenticated principal (returns `401` otherwise).
  - Resolves tenant memberships from Keycloak `groups` claims (with legacy `memberships` fallback) and validates the `X-Tenant-Id` header (auto-injecting only when the user has exactly one tenant membership).
  - Returns `403` when the user has no assignable role for the requested tenant; `PlatformAdmin` must still pass a valid non-empty `X-Tenant-Id` GUID header.
  - Skips only infrastructure/public paths (`/health`, `/alive`, `/openapi`, `/swagger`, `/scalar`, `/api/t`, `/api/images`, `/api/admin`, `/admin`), gRPC requests, and `[AllowAnonymous]` endpoints.
- **Endpoints & Handlers**: Always inject `ITenantContext` (`CurrentTenantContext`) and propagate `tenantContext.TenantId` into MediatR commands/queries — never accept a client-supplied `TenantId` from a request body to override the authenticated tenant.
- **EF Core Cosmos DB Partition Keys**: Always pass the strongly-typed CLR `Guid` to `WithPartitionKey(tenantId)` — **never** `tenantId.ToString()`, which causes partition mismatches or cross-partition leaks.

```csharp
// Correct — strongly-typed Guid matching HasPartitionKey(c => c.TenantId)
var contact = await dbContext.Contacts
    .AsNoTracking()
    .WithPartitionKey(request.TenantId)
    .FirstOrDefaultAsync(c => c.Id == request.ContactId, cancellationToken);

// Incorrect — never stringify the partition key
.WithPartitionKey(request.TenantId.ToString())
```

---

## 3. Tracking URL HMAC Signatures & Privacy (`InboxHero.AnalyticsService`)

- **`TrackingUrlSigner`** (`src/Services/InboxHero.AnalyticsService/Infrastructure/TrackingUrlSigner.cs`):
  - Computes and verifies URL-safe Base64 **HMAC-SHA256** signatures using `CryptographicOperations.FixedTimeEquals`:
    - Click URLs: `{linkId}:{campaignId}:{contactId}`
    - Open URLs: `{campaignId}:{contactId}`
  - Configured via `Analytics:TrackingSignatureSecret` and **fails fast on startup** in non-development environments if missing.
- **`IpHashHelper`** (`src/Services/InboxHero.AnalyticsService/Infrastructure/IpHashHelper.cs`):
  - **Never store raw IP addresses.** Hash IPs with HMAC-SHA256 using `Analytics:IpHashSecret` (`TrackingUrlSigner.IpHashKey`, falling back to SHA-256 only in development).
- **Open Redirect & HTML Safety**:
  - Click tracking must only redirect to stored, validated campaign link URLs — never arbitrary user-supplied URLs.
  - Validate template HTML/JSON payloads with `ValidHtmlAttribute` / `ValidJsonAttribute` (`src/Shared/InboxHero.Shared/Validation/`) and HTML-encode merge-tag values when rendering emails.
- **API Gateway CORS** (`src/Services/InboxHero.ApiGateway/Program.cs`):
  - Restrict origins via `Cors:AllowedOrigins` (injected by Aspire; `http(s)://localhost:4200` fallback in Development only). Never use `AllowAnyOrigin()`.

---

## 4. CI Supply Chain & Secrets Scanning

- **GitHub Actions (`.github/workflows/`)**:
  - Pin every third-party action to a **full 40-character commit SHA** with a `# vX.Y` comment (Sonar `githubactions:S7637`).
  - Use **tokenless OIDC** (`SonarSource/sonarqube-auth-action` with `permissions: id-token: write`) rather than long-lived secrets where supported.
- **Never hardcode secrets**, connection strings, API keys, or HMAC keys in code, configs, or tests. Use Aspire resource injection (`GetConnectionString(ResourceNames.X)`) or configuration providers.
- **Pre-PR Local Secrets Scan**: Before committing or opening a PR, run the local SonarQube CLI secrets scanner:

```powershell
& "$env:LOCALAPPDATA\sonarqube-cli\bin\sonar.exe" analyze secrets --base master
```
