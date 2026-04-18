# History — Frontend

> Learnings and context accumulated from working on InboxHero.

*No history recorded yet. This file will be updated as the agent works on the project.*

## Learnings

### 2026 — Auth console.log cleanup (auth flow review)

- `tenant-selector.guard.ts` and `auth-callback.component.ts` both had `accessToken` variables used exclusively for console.log debugging. After removing the logs, both variables were dead and removed.
- `tap` in `app.config.ts` APP_INITIALIZER pipe must be kept even after removing console.logs — it still calls `authService.setAccessToken()` which seeds the BehaviorSubject before guards run.
- The `getAccessToken()` in `AuthService` previously warned on empty token via `console.warn`. Removing it makes the method a clean synchronous getter — callers that care about empty tokens should guard themselves.
- `auth-callback.component.ts` still uses `OnInit` with a manual subscription. This is intentional for routing side-effects; signals don't replace imperative navigation.
- `platformAdminTenantId` in `environment.ts` is a hardcoded UUID fallback for PlatformAdmin users who have no tenant membership. This must be overridden correctly in `environment.prod.ts` for production — worth verifying.
- README "First-Time Setup" section accurately reflects PlatformAdmin auth flow (routed directly to `/`). No README update needed.
