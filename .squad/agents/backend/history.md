# History — Backend

> Learnings and context accumulated from working on InboxHero.

## Learnings

- 2026-04-18: In the ApiGateway, a global `app.MapReverseProxy().RequireAuthorization()` overrides backend `AllowAnonymous()` endpoints. For mixed public/protected proxy traffic, move auth to YARP route config and set `AuthorizationPolicy: "Anonymous"` on public routes like `/api/images/{**catch-all}`.
- 2026-04-18: Email template image management is intentionally split: `/api/templates/images` stays authenticated for upload/list/delete, while image rendering uses public `/api/images/{tenantId}/{imageId}` URLs so the browser, Unlayer preview, and email clients can fetch images without bearer headers.
- 2026-04-19: Editorconfig rule enforcement (IDE0007, IDE0011, IDE0055) changes single-line conditionals to braced blocks and adds braces to `if/return` early-exits. This increases LOC but improves consistency. Domain invariants and exception messages remain unchanged. When GlobalUsings.cs is updated, removed unused usings (e.g., `Keycloak.AuthServices.Authorization`) and add ASP.NET namespaces used across endpoints (`Microsoft.AspNetCore.Routing`, `.Builder`, `.Diagnostics`, `.Mvc`).
- 2026-04-19: Platform admin endpoints that list cross-tenant data (e.g., `GET /api/admin/tenants`) must not require an `X-Tenant-Id` header. Add `/api/admin` to `TenantMiddleware.IsInfrastructureEndpoint()` skip paths. These endpoints use `RequireAuthorization(InboxHeroPolicies.RequiresPlatformAdmin)` to ensure only platform admins can access them.
