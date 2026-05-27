# History — Frontend

> Learnings and context accumulated from working on InboxHero.

## Learnings

### 2026 — Contact schema: dynamic custom fields and schema management UI

- `ContactSchema` and `FieldDefinition` types added to `features/contacts/models/contact.model.ts`. `FieldType` is a union `'Text' | 'Number' | 'Date' | 'Boolean' | 'Url'`.
- `ContactsService.getSchema()` catches 404/errors with `catchError(() => of(null))` so a missing schema is a `null` return, never an error toast.
- `ContactFormDialogComponent` is now `OnInit`. A separate `customFieldsGroup` FormGroup is nested inside the main `form` as `customFields`. `FormControl` entries are added dynamically in `ngOnInit` after loading the schema. Static fields (phoneNumber, company, jobTitle) are always present; custom field section only renders when `schema()?.fieldDefinitions?.length` is truthy.
- `ContactSchemaComponent` lives at `features/settings/contact-schema/`. It uses an inline "add field" row (not a dialog) with a regex-validated name field (`/^[a-zA-Z][a-zA-Z0-9_]*$/`), type select, required checkbox, and per-row delete buttons. Save calls `createSchema` on first save and `updateSchema` on subsequent saves.
- `SettingsComponent` drops `CommonModule` (was leftover) and imports `ContactSchemaComponent` directly. The new Contact Properties card appears below the Platform Administration card in the settings page.
- `SegmentFormDialogComponent` now implements `OnInit`, injects `ContactsService`, and loads the schema to extend `fieldOptions` with `customFields.<name>` prefixed entries. `fieldOptions` is a signal — the template was updated from `@for (field of fieldOptions; ...)` to `@for (field of fieldOptions(); ...)`.
- Duplicate toast rule: `ContactSchemaComponent.addField()` calls `notifications.error()` for the duplicate-name guard (this is a local validation error, NOT an HTTP error, so no interceptor conflict).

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


### 2026-04-23 — Team role management UI (Edit Roles dialog + PlatformAdmin access)

- `isTenantOwner` signal in `team-list.component.ts` was renamed to `canManageTeam`.
  The check now includes both `TenantOwner` and `PlatformAdmin` roles, because PlatformAdmin
  selects a tenant at login and carries `X-Tenant-Id` for the whole session — same flow as TenantOwner.
- `TeamService.updateMemberRoles(tenantId, userId, roles)` added — a `PUT` to
  `/tenant-management/tenants/{tenantId}/members/{userId}/roles` with `{ roles }` body.
- `EditRolesDialogComponent` created at `features/team/edit-roles/`. Receives a `TeamMember` via
  `MAT_DIALOG_DATA`, exposes role checkboxes via a `signal<RoleOption[]>`, uses `computed()` for
  `selectedRoles`, and saves with `teamService.updateMemberRoles()`. Save button is disabled while
  submitting or when no roles are selected.
- Error callbacks in `team-list.component.ts` (`loadMembers`, `removeMember`) were cleaned up to
  only reset loading state — the global `errorInterceptor` already shows the error toast, so
  component-level `notifications.error()` calls were removed to prevent duplicate toasts.
  Same pattern applied to `EditRolesDialogComponent.save()` error callback.
- The access-denied message now reads "TenantOwner or PlatformAdmin role".


### 2026-04-19 — EditorConfig rules cleanup code review

- Reviewed `template-image-url.util.ts` and confirmed the refactoring from inline string replacement to proper URL parsing and normalization is clean. The util handles all edge cases: absolute URLs with `http://localhost:5001/api/images`, relative `/images/...` paths, URLs with basePath prefix, and query strings/hashes.
- `template-image-url.util.spec.ts` covers the major flows: relative paths, absolute URL rewriting, unrelated URLs left untouched, and recursive normalization through nested objects. All 4 tests pass in Karma.
- `unlayer-editor.component.spec.ts` is a proper regression guard for the MatDialog circular dependency fix — it opens the dialog, flushes the HTTP request, and asserts the overlay renders without throwing. Follows the established pattern of stubbing `EmailEditorModule` with a standalone stub component.
- Both component changes (`image-library-dialog.component.ts`, `unlayer-editor.component.ts`) correctly import and use `resolveTemplateImageUrl()` and `normalizeTemplateImageUrls()`. Components remain standalone, signals usage is preserved, no subscriptions introduced.
- `environment.ts` change from `http://localhost:5000/api` to `https://g65x8l92-5001.euw.devtunnels.ms/api` is a dev tunnel URL — **this is a local dev config change that should NOT be merged**. It would break other developers' local setups. This must be reverted before merge.

### 2026-04-19 — Sign Out placement and sidebar action pattern

- Sign Out belongs in the sidebar footer (next to Settings), not on the login page
- Use `mat-list-item` with `(click)` on a `<button>` element for non-navigation actions in the sidebar so it matches the nav item visual style without needing `routerLink`

### 2026-04-19 — Tenant name display and Switch Tenant moved to Settings

- `TenantSummary` interface in `core/services/admin.service.ts` now has `name?: string` (optional, defensive fallback to `tenantId` if absent)
- Tenant selector card for PlatformAdmin now shows `tenant.name` as the primary `<h3>` label and renders the abbreviated `tenantId` below it in a greyed monospace `tenant-id-label` span only when a name exists
- "Switch Tenant" button moved from the sidebar footer to the Settings page inside a "Platform Administration" mat-card section, visible only to PlatformAdmin users (`computed(() => authService.hasRole('PlatformAdmin'))`)
- Sidebar no longer imports `Router`, `AuthService`, or `computed` — no longer needed after removing the switch tenant action
- Settings component gained `isPlatformAdmin` computed signal and `Router` injection to support `switchTenant()` navigation to `/select-tenant`

### 2026-04-23 — Invitation acceptance flow: hosted password setup return path fix

- **Problem:** Keycloak-hosted password setup creates the user but does NOT authenticate them. Previous flow assumed authentication after password setup, causing the `?complete=true` return path to never trigger invitation acceptance.
- **Solution:** Split `tryCompleteAfterHostedFlow()` into two distinct paths:
  1. **Password setup flow** (`requiresPasswordSetup=true` + `?complete=true`): Accept invitation immediately without checking auth state. User is not authenticated yet. Show success message with "Sign in to access your workspace."
  2. **Existing user flow** (`requiresPasswordSetup=false` + authenticated): Check `pendingInvitationToken` from sessionStorage, verify email match, then accept.
- **Token exposure reduction:** Clear `this.token` immediately before `acceptInvitation()` completes. Token lives only in component memory during active flow, not persisted beyond what's needed.
- **URL handling:** Pass explicit `returnUrl` to backend's `start-hosted-password-setup` endpoint with `?complete=true` query param. Backend handles Keycloak redirect configuration.
- All URL construction uses `window.location.origin`, which correctly resolves to `http://localhost:4200` in local dev (not hardcoded `https://`).
- `AcceptInvitationService.startHostedPasswordSetup()` now takes `returnUrl` as a parameter.

### 2026-04-25 — Invitation flow: complete-keycloak-auth integration

- **Integration gap:** Backend introduced two-phase invitation flow requiring authenticated `POST /invitations/complete-keycloak-auth` before anonymous `POST /invitations/accept`. Angular flow was missing the first step for existing-user sign-ins.
- **Solution:** For existing-user flow (`requiresPasswordSetup=false` + authenticated), call `completeKeycloakAuth()` first, then `acceptInvitation()` on success. Password-setup flow remains unchanged (accepts directly without auth).
- **New method:** `AcceptInvitationService.completeKeycloakAuth(token)` added — calls authenticated `/invitations/complete-keycloak-auth` endpoint.
- **New component method:** `completeKeycloakAuthThenAccept(preview)` wraps the two-step flow: sets `isSubmitting`, calls `completeKeycloakAuth()`, then chains to `completeInvitation()` on success.
- **Token minimization:** `completeInvitation()` no longer sets `isSubmitting` (handled by caller). Token cleared immediately before `acceptInvitation()` call.
- Password setup return path (`?complete=true`) bypasses `completeKeycloakAuth` entirely — user is not authenticated, so it goes straight to `acceptInvitation()` as before.

### 2026-04-25 — PlatformAdmin unauthorized redirect bug analysis

- **Bug:** After PR #47, PlatformAdmin users are redirected to `/unauthorized` immediately after login instead of being sent to `/select-tenant`.
- **Root cause:** `tenant-selector.guard.ts` line 29 checks for PlatformAdmin role with case-insensitive string match `r.toLowerCase() === 'platformadmin'`. If Keycloak sends the role with different casing or format (e.g., `'platform_admin'`, `'PLATFORM_ADMIN'`, `'platform-admin'`), the check fails.
- **Bug trigger:** When `isPlatformAdmin` is false AND `memberships.length === 0` (both true for PlatformAdmin users), line 47-48 redirect to `/unauthorized` instead of `/select-tenant`.
- **Inconsistency:** Three different places check for PlatformAdmin role: `tenant-selector.guard.ts` line 29, `permission-mapper.ts` line 38 (both case-insensitive), and `permission-mapper.ts` line 4 RolePermissions map (exact case 'PlatformAdmin'). The guard has its own duplicate role check instead of using AuthorizationService.
- **Debug output:** Guard has console.log on lines 32-38 showing `isPlatformAdmin`, `membershipsCount`, and `activeTenantId`. If `isPlatformAdmin: false` and `membershipsCount: 0`, redirect to unauthorized happens.
- **Fix options:** (1) Ensure Keycloak sends exact 'PlatformAdmin' string in JWT `realm_access.roles`, (2) Update guard to handle multiple role name formats, or (3) Refactor guard to use `AuthorizationService.isPlatformAdmin()` signal instead of duplicating role logic.
- **Investigation needed:** Check actual JWT token from Keycloak to confirm exact role string being sent in `realm_access.roles` array.
- Full analysis documented in `.squad/decisions/inbox/frontend-admin-auth-bug.md`.
- 2026-05-27: **Session 2026-05-27-contact-custom-properties — Contact Schema UI Implementation:** Implemented Angular frontend support for custom contact properties across three areas: (1) Contact form dialog now supports static fields (phoneNumber, company, jobTitle) plus dynamic custom fields loaded from schema (required validators applied per field.isRequired). (2) New ContactSchemaComponent settings page with inline add-field form (name, type, required checkbox) and per-row delete; save calls createSchema if new, updateSchema if existing (upsert pattern). (3) Segment builder enhanced: fieldOptions as signal<>, schema loaded on init, custom field definitions appended with \customFields.{name}\ prefix matching Elasticsearch nested field paths. Learned: catchError(() => of(null)) on getSchema() prevents error interceptor toast for expected 404 (schema not yet created). Inline add-field row keeps UX lightweight without extra dialog layer. Removed unnecessary CommonModule from SettingsComponent as standalone + built-in control flow eliminated the need. Contact model, ContactSchema interfaces, and service methods (getSchema, createSchema, updateSchema) all properly typed with Record<string, string> for customFields.
