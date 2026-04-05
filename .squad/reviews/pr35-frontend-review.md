# PR #35 Frontend Self-Review

## ✅ Looks good

- **OIDC integration**: AuthService correctly wraps OidcSecurityService. Login (`authorize()`), logout (`logoff()`), and `checkAuth()` are properly implemented.
- **Standalone components**: All components are standalone with correct `imports` arrays. No NgModules detected.
- **DI pattern**: All components and services use `inject()` — zero constructor injection.
- **Signal usage**: Component state uses signals (`isLoading`, `members`, `selectedTenantId`, etc.) consistently.
- **Template syntax**: Modern control flow (`@if`, `@for`, `@else`) used throughout — no `*ngIf`, `*ngFor`, or `*ngSwitch`.
- **Route guards**: All protected routes (`/dashboard`, `/contacts`, `/segments`, `/templates`, `/campaigns`, `/team`, `/settings`) use both `authGuard` and `tenantSelectorGuard`. Unauthenticated routes (`/login`, `/auth/callback`) correctly omit guards. `/select-tenant` uses only `authGuard`.
- **Guard logic**: `tenantSelectorGuard` handles 0 tenants (redirect to login), 1 tenant (auto-select and allow), 2+ tenants without selection (redirect to `/select-tenant`).
- **hasRole()**: Case-insensitive comparison implemented correctly (`r.toLowerCase() === role.toLowerCase()`).
- **currentTenantId()**: Reads from `sessionStorage.getItem('currentTenantId')` — scoped to browser tab.
- **Team Management API**: Service methods call correct paths (`/tenant-management/tenants/{tenantId}/members`, `/tenant-management/tenants/{tenantId}/invitations`).
- **Dialog patterns**: Uses `MatDialog` + `MAT_DIALOG_DATA` injection correctly. `ConfirmDialogComponent` used for destructive actions.
- **LoginComponent branding**: Matches spec — gradient background (`#1f2937` to `#0f766e`), white card, teal accent (`#14b8a6`), single "Sign In" CTA.
- **AuthCallbackComponent**: Shows spinner while processing, redirects to `/dashboard` on success, `/login` on failure.
- **TenantSelectorComponent**: Displays tenant picker with roles shown as chips, handles selection state, auto-redirects for single membership.
- **NotificationService**: Used correctly for success messages in `next:` callbacks. No duplicate error toasts in `error:` callbacks (errorInterceptor handles those).
- **Computed signals**: InviteMemberDialogComponent uses `computed()` for `selectedRoles` and `canSubmit` — reactive and idiomatic.
- **Error handling**: All HTTP subscriptions have `error:` callbacks that reset loading state. Global errorInterceptor shows toasts and rethrows.
- **styleUrl (singular)**: All components use `styleUrl` — not deprecated `styleUrls`.
- **Copy to clipboard**: InviteMemberDialogComponent uses `navigator.clipboard.writeText()` with success notification.
- **Lazy loading**: All feature routes use `loadComponent` or `loadChildren` — no eager imports.
- **Interceptor order**: `app.config.ts` registers interceptors as `[apiInterceptor, authInterceptor, errorInterceptor]` — correct order (API URL rewrite → Auth headers → Error handling).
- **Environment structure**: Both `environment.ts` and `environment.prod.ts` have consistent shape (`apiUrl`, `keycloakUrl`, `unlayerProjectId`).

---

## ⚠️ Minor issues (should fix before merge)

- **authInterceptor: Missing Keycloak URL exclusion** (line 5-20)  
  The interceptor injects `Authorization: Bearer` and `X-Tenant-Id` on **every** request. This breaks OIDC token requests to Keycloak because Keycloak's token endpoint rejects JWTs in the Authorization header. You must exclude Keycloak URLs:
  ```typescript
  if (!token) return next(req);
  // NEW: Skip auth headers for Keycloak requests
  if (req.url.includes(environment.keycloakUrl)) return next(req);
  ```
  Without this, silent token renewal and OIDC callbacks will fail.

- **team-list.component.html: Uses deprecated MatTable structural directives** (lines 26-27, 34-39, 56-57)  
  Uses `*matHeaderCellDef`, `*matCellDef`, `*matHeaderRowDef`, `*matRowDef` — these are deprecated with Angular 21 standalone components. You should either:
  1. Import `CommonModule` (not ideal, but required for MatTable's structural directives), OR
  2. Refactor to a non-table UI (cards, list items) using native `@for` loops.  
  **Recommendation**: Add `CommonModule` to imports for now (MatTable requires it), but file a tech debt ticket to refactor to a card-based layout.

- **environment.ts: Hardcoded dev tunnel URL** (line 3)  
  `apiUrl: 'https://sgsz0r6t-5001.euw.devtunnels.ms/api'` is a dev tunnel that will break when the tunnel session expires. Should be `http://localhost:5001/api` for local Aspire orchestration.

- **auth.config.ts: Missing `keycloakRealm` and `keycloakClientId`** (lines 1-17)  
  The config hardcodes `'inboxhero'` realm and `'inboxhero-web'` client ID. These should come from `environment.keycloakRealm` and `environment.keycloakClientId` to support multi-environment config. Update:
  ```typescript
  authority: `${environment.keycloakUrl}/realms/${environment.keycloakRealm}`,
  clientId: environment.keycloakClientId,
  ```

- **environment.ts and environment.prod.ts: Missing keycloakRealm and keycloakClientId** (multiple files)  
  Both environment files should add:
  ```typescript
  keycloakRealm: 'inboxhero',
  keycloakClientId: 'inboxhero-web'
  ```

- **tenant-selector.component.html: Shows raw GUID for tenant name** (line 19)  
  `{{ membership.tid }}` displays `abc123-...` GUID. Should either:
  1. Call a backend endpoint to resolve tenant GUIDs to friendly names, OR
  2. Store tenant names in JWT (if feasible), OR
  3. Show a placeholder like "Workspace 1", "Workspace 2" with index-based labeling.  
  **For now**: Consider `"Workspace"` as fallback label instead of GUID.

- **app.component.html: Sidebar always rendered** (lines 2-5)  
  The sidebar is rendered unconditionally, even on `/login`, `/auth/callback`, and `/select-tenant` pages where it should be hidden. Wrap in `@if` check:
  ```html
  @if (shouldShowSidebar()) {
    <app-sidebar [isOpen]="isSidebarOpen" (toggle)="toggleSidebar()"></app-sidebar>
  }
  ```
  Add a signal/computed in `app.component.ts`:
  ```typescript
  private router = inject(Router);
  shouldShowSidebar = computed(() => {
    const url = this.router.url;
    return !url.startsWith('/login') && !url.startsWith('/auth/callback') && !url.startsWith('/select-tenant');
  });
  ```
  (Requires router event subscription or signal-based router state.)

- **team-list.component.ts: Missing role guard** (lines 46-51)  
  The component checks `isTenantOwner()` in `ngOnInit()` and shows an error message in the template if false. However, the route is **not** protected — any authenticated user can navigate to `/team` even if they don't have `TenantOwner` role. Should either:
  1. Add a `canActivate` function guard that checks `authService.hasRole('TenantOwner')`, OR
  2. Accept the current UI-based check (less secure, but simpler for v1).  
  **Recommendation**: Add route guard for consistency with backend authorization.

---

## 🔴 Blocking issues (must fix)

- **authInterceptor: Breaks OIDC token requests** (line 5-20)  
  Same as the minor issue above, but elevated to blocking because it **will break silent token renewal** in production. Without the Keycloak URL exclusion, OIDC library requests to Keycloak will fail with 401/400 errors when the interceptor injects a JWT into the Authorization header. This is a **critical auth flow bug**.

- **auth.config.ts: Missing error handling config** (lines 1-17)  
  The OIDC config does not specify `unauthorizedRoute` or `forbiddenRoute`. If OIDC fails (e.g., invalid token, expired session), the library will throw unhandled errors. Add:
  ```typescript
  unauthorizedRoute: '/login',
  forbiddenRoute: '/login',
  ```

- **auth.service.ts: No PlatformAdmin role check** (lines 48-54)  
  `hasRole()` only checks tenant-scoped roles in the `memberships` claim. It does **not** check for `PlatformAdmin` in `realm_access.roles` claim. Per `docs/auth-architecture.md` and `.squad/decisions.md`, PlatformAdmin is a **global realm role**. Add:
  ```typescript
  hasRole(role: string): boolean {
    // Check realm role first (e.g., PlatformAdmin)
    const userData = this.oidc.getUserData() as any;
    if (userData?.realm_access?.roles?.some((r: string) => r.toLowerCase() === role.toLowerCase())) {
      return true;
    }
    // Then check tenant-scoped roles
    const tenantId = this.currentTenantId();
    if (!tenantId) return false;
    const memberships = this.getMemberships();
    const membership = memberships.find(m => m.tid === tenantId);
    return membership?.roles.some(r => r.toLowerCase() === role.toLowerCase()) ?? false;
  }
  ```
  Without this, PlatformAdmin users cannot access platform-wide features.

- **AuthCallbackComponent: No error handling** (lines 17-24)  
  The `checkAuth()` subscription has no `error:` callback. If OIDC processing fails (e.g., invalid code, network error), the user will be stuck on the spinner screen forever. Add:
  ```typescript
  this.oidc.checkAuth().subscribe({
    next: ({ isAuthenticated }) => { /* existing logic */ },
    error: () => this.router.navigate(['/login'])
  });
  ```

---

## 💡 Suggestions (optional improvements)

- **AuthService: Extract MembershipClaim to shared models**  
  `MembershipClaim` is defined inline at the top of `auth.service.ts` (lines 5-8). It's also duplicated in `tenant-selector.component.ts` (lines 9-12). Extract to `core/models/membership-claim.model.ts` for reuse.

- **TenantSelectorComponent: Fetch tenant names from backend**  
  Displaying raw GUIDs is a poor UX. Consider adding a `/tenant-management/tenants` endpoint that returns `{ id: string; name: string }[]` and renders friendly names.

- **Team Management: Add pagination**  
  `TeamService.getMembers()` returns `TeamMember[]` (unbounded array). For large teams (100+ members), this will be slow. Consider adding pagination query params (`?page=1&pageSize=50`) and using the shared `PaginationComponent`.

- **InviteMemberDialogComponent: Add "Send email" checkbox**  
  Currently only returns an invitation URL (copy-to-clipboard). Consider adding an option to send the invitation via email (requires backend email-sending integration).

- **Sidebar: Add logout button**  
  Currently no UI to trigger logout. Add a logout button/icon to the sidebar footer that calls `authService.logout()`.

- **AuthService: Use toSignal() for reactive state**  
  `isAuthenticated$` and `userData$` are observables. Consider converting to signals using `toSignal()` for consistent reactive state model:
  ```typescript
  readonly isAuthenticated = toSignal(this.oidc.isAuthenticated$.pipe(map(({ isAuthenticated }) => isAuthenticated)), { initialValue: false });
  readonly userData = toSignal(this.oidc.userData$);
  ```

- **TenantSelectorGuard: Edge case — user removes last membership**  
  If a user is active in a tenant, then a `TenantOwner` removes them while they're using the app, the next API call will fail with 403. Consider adding a global 403 interceptor that clears `currentTenantId` and redirects to `/select-tenant`.

- **Environment config: Move to app initializer**  
  Hardcoded environment files make multi-stage deployment (dev/staging/prod) cumbersome. Consider loading config from `/api/config` endpoint at app startup via `APP_INITIALIZER`.

- **TypeScript strict mode: Enable strictNullChecks**  
  Several places use non-null assertions (`.value!`, `currentTenantId()!`) that could fail at runtime. Enable `strictNullChecks` in `tsconfig.json` to catch these.

---

## Summary

**Must fix before merge:**
1. authInterceptor — exclude Keycloak URLs
2. auth.config.ts — add `unauthorizedRoute` and `forbiddenRoute`
3. auth.service.ts — add `realm_access.roles` check for PlatformAdmin
4. auth-callback.component.ts — add error handling to `checkAuth()`

**Should fix before merge:**
5. team-list.component.html — import CommonModule for MatTable structural directives
6. environment.ts — use `localhost:5001` instead of dev tunnel
7. auth.config.ts + environments — parameterize realm and clientId
8. app.component.html — hide sidebar on auth pages
9. Consider tenant name resolution (GUID → friendly name)

**Nice to have:**
10. Extract MembershipClaim to shared model
11. Add pagination to team list
12. Add logout button to sidebar
13. Use `toSignal()` for reactive auth state

---

**Overall assessment**: The implementation is **solid** but has **4 blocking auth bugs** that will break OIDC flows in production. Once those are fixed, the code is merge-ready. The MatTable structural directive issue is a known Angular 21 + standalone component quirk — it's acceptable to import CommonModule for now and refactor later.
