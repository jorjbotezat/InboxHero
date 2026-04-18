# History — Frontend

> Learnings and context accumulated from working on InboxHero.

## Learnings

### 2026 — Auth console.log cleanup (auth flow review)

- `tenant-selector.guard.ts` and `auth-callback.component.ts` both had `accessToken` variables used exclusively for console.log debugging. After removing the logs, both variables were dead and removed.
- `tap` in `app.config.ts` APP_INITIALIZER pipe must be kept even after removing console.logs — it still calls `authService.setAccessToken()` which seeds the BehaviorSubject before guards run.
- The `getAccessToken()` in `AuthService` previously warned on empty token via `console.warn`. Removing it makes the method a clean synchronous getter — callers that care about empty tokens should guard themselves.
- `auth-callback.component.ts` still uses `OnInit` with a manual subscription. This is intentional for routing side-effects; signals don't replace imperative navigation.
- `platformAdminTenantId` in `environment.ts` is a hardcoded UUID fallback for PlatformAdmin users who have no tenant membership. This must be overridden correctly in `environment.prod.ts` for production — worth verifying.
- README "First-Time Setup" section accurately reflects PlatformAdmin auth flow (routed directly to `/`). No README update needed.

### 2026-04-18 — Unlayer image library dialog fix

- `src/Web/InboxHero.Web/src/app/features/templates/editor/unlayer-editor.component.ts` must inject `MatDialog` without importing `MatDialogModule` in the standalone component `imports`. The service is already provided globally; pulling the module into the route component created the circular `_Location` graph when `dialog.open(...)` ran.
- `src/Web/InboxHero.Web/src/app/features/templates/editor/image-library-dialog/image-library-dialog.component.ts` can stay as a normal standalone dialog import. The regression lived in the opener injector scope, not in the dialog component itself.
- `src/Web/InboxHero.Web/src/app/features/templates/editor/unlayer-editor.component.spec.ts` is the regression guard. It opens the dialog, flushes the `/templates/images?page=1&pageSize=12` request, and asserts the overlay renders the “Image Library” title without throwing.


📌 Team update (2026-04-18T20:17:08Z): Merged decisions on standalone dialog opener pattern and regression testing approach — decided by Frontend, Testing
