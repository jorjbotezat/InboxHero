# InboxHero Squad — Current Focus

## Active Workstreams

- **Auth & TenantManagementService** — 8 PRs (#36–#43) review complete. All 29 comments addressed. Ready to merge in dependency order.
- **EmailSendingService** — Building the Akka.NET-based high-throughput email dispatch pipeline
- **AnalyticsService** — Completing campaign performance dashboards and tracking endpoints
- **Core Platform** — Maintaining contacts, segmentation, campaigns, and email templates

## Phase

Phase 1 (Auth Layer & TenantManagementService rollout) — PR #36–#43 review complete, merging in progress. Merge order: #36 → #37 → #38 → #39 → #40 → #41 → #42 → #43 (stacked dependencies).

**Previous:** Phase 2 (Engagement Tracking: opens, clicks, link tokenization) → Phase 3 (Analytics: campaign metrics, engagement analytics, segment performance) transition.

## Priorities

1. **Merge PR #36–#43 in stacked order** — All review comments resolved, 5 critical bugs fixed, ready to integrate
2. **Continue EmailSendingService and AnalyticsService** — Parallel workstreams while PR #36–#43 merge
3. **Worktree pattern adoption** — Future parallel branch work uses git worktrees from `inboxhero-splits/`
