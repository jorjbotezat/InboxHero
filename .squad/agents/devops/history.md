# History — DevOps

> Learnings and context accumulated from working on InboxHero.

## 2025-05-14: Invitation Flow Infrastructure Fixes

**Context:** Code review identified two config/infrastructure issues blocking the invitation acceptance flow.

**Issue 1 — API Gateway blocking anonymous endpoints:**
- TenantManagementService has three `[AllowAnonymous]` invitation endpoints: `/invitations/preview`, `/invitations/accept`, `/invitations/start-hosted-password-setup`
- API Gateway had single tenant-management route with `AuthorizationPolicy: Default`, blocking all unauthenticated requests
- **Fix:** Added dedicated `tenant-management-invitations-route` with `AuthorizationPolicy: Anonymous`, positioned **before** the catch-all route (YARP route order matters!)
- **Learning:** In YARP, more specific routes must come first. Use separate routes when auth requirements differ within the same service.

**Issue 2 — Local URL scheme mismatch:**
- TenantManagementService `appsettings.json` had `FrontendBaseUrl: "https://localhost:4200"`
- But Keycloak realm export, AppHost, and Angular all use `http://localhost:4200`
- This caused redirect mismatches and broken links in invitation emails
- **Fix:** Verified config already uses `http://localhost:4200` (likely fixed in earlier work)
- **Learning:** Local dev frontend runs on HTTP; backend services use HTTPS. Always check AppHost and Keycloak realm config when wiring URLs.

**Decisions written:**
- `.squad/decisions/inbox/devops-gateway-invitation-auth.md` — gateway route strategy
- `.squad/decisions/inbox/devops-local-url-scheme.md` — local URL conventions

**Key Takeaway:** Gateway config and service-level auth attributes must align. When a service has mixed auth requirements (some endpoints anonymous, others protected), use dedicated YARP routes with appropriate ordering.

## Learnings

- EventCatalog lives at `docs/eventcatalog/`.
- Build the catalog with `npm run build` from `docs/eventcatalog/`.
- CI for the catalog is wired through `.github/workflows/eventcatalog.yml`.

