# History — Frontend

> Learnings and context accumulated from working on InboxHero.

## Learnings

### 2026-04-19 — Keycloak registration URL and signal-based auth route detection

- The Keycloak registration URL pattern is: `{authority}/protocol/openid-connect/registrations?client_id={clientId}&redirect_uri={encodedRedirectUri}&response_type=code&scope=openid`. Use `window.location.href = url` to navigate to it.
- `AuthService.register()` builds this URL from `environment.keycloakUrl`, the `AUTH_CONFIG_ID` constant (`'inboxhero-web'`), and `window.location.origin` for the redirect URI (must be URL-encoded with `encodeURIComponent`).
- For signal-based auth route detection in `AppComponent`: inject `Router`, use `toSignal(router.events.pipe(filter(e => e instanceof NavigationEnd), map(e => e.urlAfterRedirects)), { initialValue: router.url })` to get the current URL as a signal, then `computed(() => url().startsWith('/login') || ...)` for `isAuthRoute`. No async pipe or manual subscribe needed.
- Auth routes (`/login`, `/auth`, `/select-tenant`) must suppress both the sidebar component (via `@if (!isAuthRoute())`) and the sidebar layout offset (via `[class.sidebar-collapsed]="!isSidebarOpen || isAuthRoute()"`).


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

### 2026-04-18 — Template image URL tracing and normalization

- `TemplatesService.listImages()` and `uploadImage()` are authenticated `HttpClient` calls to `/templates/images`, so Angular adds Bearer and `X-Tenant-Id` through the interceptors before they become `/api/templates/images`.
- The backend returns image metadata with `url: "/images/{tenantId}/{imageId}"`, which is meant to be a public asset route. Once that URL leaves `HttpClient` and is used in `<img>` tags, Unlayer, or clipboard text, no Angular auth interceptor participates anymore.
- `src/Web/InboxHero.Web/src/app/features/templates/template-image-url.util.ts` now centralizes public image URL normalization so the editor, image library, and saved Unlayer designs all use the current public API origin consistently instead of mixing relative `/images/...` paths with baked-in older hosts.
- The Angular client does **not** call bare `/api/images`; it calls authenticated `/api/templates/images` for metadata and then public `/api/images/{tenantId}/{imageId}` for the asset itself. If a deployed environment still returns `401` for image assets, it is behind the current anonymous gateway image-route config rather than dropping auth in the browser.


📌 Team update (2026-04-18T20:17:08Z): Merged decisions on standalone dialog opener pattern and regression testing approach — decided by Frontend, Testing

### 2026-04-19 — EditorConfig rules cleanup code review

- Reviewed `template-image-url.util.ts` and confirmed the refactoring from inline string replacement to proper URL parsing and normalization is clean. The util handles all edge cases: absolute URLs with `http://localhost:5001/api/images`, relative `/images/...` paths, URLs with basePath prefix, and query strings/hashes.
- `template-image-url.util.spec.ts` covers the major flows: relative paths, absolute URL rewriting, unrelated URLs left untouched, and recursive normalization through nested objects. All 4 tests pass in Karma.
- `unlayer-editor.component.spec.ts` is a proper regression guard for the MatDialog circular dependency fix — it opens the dialog, flushes the HTTP request, and asserts the overlay renders without throwing. Follows the established pattern of stubbing `EmailEditorModule` with a standalone stub component.
- Both component changes (`image-library-dialog.component.ts`, `unlayer-editor.component.ts`) correctly import and use `resolveTemplateImageUrl()` and `normalizeTemplateImageUrls()`. Components remain standalone, signals usage is preserved, no subscriptions introduced.
- `environment.ts` change from `http://localhost:5000/api` to `https://g65x8l92-5001.euw.devtunnels.ms/api` is a dev tunnel URL — **this is a local dev config change that should NOT be merged**. It would break other developers' local setups. This must be reverted before merge.

### 2026-04-19 — Sign Out placement and sidebar action pattern

- Sign Out belongs in the sidebar footer (next to Settings), not on the login page
- Use `mat-list-item` with `(click)` on a `<button>` element for non-navigation actions in the sidebar so it matches the nav item visual style without needing `routerLink`

### 2026-04-19 — Platform Admin tenant selector and AdminService

- Created `core/services/admin.service.ts` to encapsulate admin-only endpoints like `GET /tenant-management/admin/tenants` that return all tenants for PlatformAdmin users
- PlatformAdmin users now must select a tenant explicitly via `/select-tenant` instead of bypassing tenant selection
- `TenantSelectorComponent` supports dual flow: regular users see their JWT-based memberships; PlatformAdmin users fetch all tenants from `AdminService.getAllTenants()` and pick one to impersonate
- Added "Switch Tenant" button to sidebar footer (PlatformAdmin only) with `swap_horiz` icon — navigates to `/select-tenant` to allow switching context between tenants
- Import path for `AuthService` in `sidebar.component.ts` is `../../../core/auth/auth.service` (3 levels up from `shared/components/sidebar`)
- Backend agent had already updated `tenant-selector.guard.ts`, `auth.interceptor.ts`, and `TenantSelectorComponent` for the PlatformAdmin flow; frontend agent only added `AdminService` and sidebar Switch Tenant UI

