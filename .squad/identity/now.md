# InboxHero Squad — Current Focus

## Active Workstreams

- **Auth & TenantManagementService** — Implementing full authentication, authorization, and tenant management layer using Keycloak as IdP (Phase 1 in progress)
- **EmailSendingService** — Building the Akka.NET-based high-throughput email dispatch pipeline
- **AnalyticsService** — Completing campaign performance dashboards and tracking endpoints
- **Core Platform** — Maintaining contacts, segmentation, campaigns, and email templates

## Phase

**Auth Phase 1 (active):** Design Review + Aspire registration + Shared auth primitives running in parallel on branch `squad/auth-tenant-management-layer`.

Phase 2 (after Phase 1): TenantManagementService scaffold, EF migrations, ApiGateway JWT config.
Phase 3 (after Phase 2): Secure existing services, Angular OIDC integration.
Phase 4 (after Phase 3): Security audit, integration tests.

## Priorities

1. Complete auth & TenantManagementService layer (Phases 1–4 in progress)
2. Complete EmailSendingService actor pipeline
3. Finalize AnalyticsService materialized views and tracking endpoints
4. Maintain stability of existing services
