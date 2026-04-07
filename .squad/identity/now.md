# InboxHero Squad — Current Focus

## Active Workstreams

- **Auth & TenantManagementService** — 8 PRs (#36–#43) in review. Focus: parallel review of Keycloak wiring (AppHost), JWT routes (ApiGateway), OIDC integration (web), and service hardening
- **EmailSendingService** — Building the Akka.NET-based high-throughput email dispatch pipeline
- **AnalyticsService** — Completing campaign performance dashboards and tracking endpoints
- **Core Platform** — Maintaining contacts, segmentation, campaigns, and email templates

## Phase

Phase 1 (Auth Layer & TenantManagementService rollout) in progress. PR #35 split into 8 incremental, dependency-chained PRs to enable parallel review.

**Previous:** Phase 2 (Engagement Tracking: opens, clicks, link tokenization) → Phase 3 (Analytics: campaign metrics, engagement analytics, segment performance) transition.

## Priorities

1. **Complete PR #36–#43 review cycle** — 8-PR auth/TenantManagement sequence; dependency order: #36 → #37 → #38/etc.
2. **Fix Keycloak wiring bugs in PR #37** ✅ Done (2 commits)
3. **Fix OIDC integration bugs in PR #41** ✅ Done (1 commit)
4. Continue EmailSendingService and AnalyticsService workstreams in parallel
