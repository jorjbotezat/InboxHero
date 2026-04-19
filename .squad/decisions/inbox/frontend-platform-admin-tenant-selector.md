# Decision: Platform Admin Tenant Selector UI

**Date:** 2026-04-19  
**By:** Frontend Engineering Agent  
**Status:** Implemented

## Context

PlatformAdmin users need to select a tenant context before accessing InboxHero's tenant-scoped features. Previously, PlatformAdmins bypassed tenant selection entirely and used a hardcoded fallback tenant ID from environment config. This prevented them from switching between tenants or managing multiple tenant contexts.

## Decision

Implement a dual-flow tenant selector:
- **Regular users**: select from their JWT-based membership claims (existing flow)
- **PlatformAdmin users**: select from all tenants via `GET /tenant-management/admin/tenants` API

Components:
- `AdminService` (`core/services/admin.service.ts`): calls admin-only endpoints
- `TenantSelectorComponent`: detects PlatformAdmin role and switches flow
- "Switch Tenant" button in sidebar footer (visible to PlatformAdmin only)

## Implementation

### AdminService

```typescript
@Injectable({ providedIn: 'root' })
export class AdminService {
  getAllTenants(): Observable<TenantSummary[]> {
    return this.http.get<TenantSummary[]>('/tenant-management/admin/tenants');
  }
}
```

### TenantSelectorComponent logic

```typescript
ngOnInit(): void {
  const isPlatformAdmin = this.authService.hasRole('PlatformAdmin');
  this.isPlatformAdmin.set(isPlatformAdmin);

  if (isPlatformAdmin) {
    this.adminService.getAllTenants().subscribe(tenants => {
      this.adminTenants.set(tenants);
    });
  } else {
    this.memberships.set(this.authService.getMemberships());
  }
}
```

### Sidebar "Switch Tenant" button

```html
@if (isPlatformAdmin()) {
  <button mat-list-item class="nav-item switch-tenant-item" (click)="switchTenant()">
    <mat-icon matListItemIcon>swap_horiz</mat-icon>
    <span matListItemTitle>Switch Tenant</span>
  </button>
}
```

## Consequences

- **Positive**: PlatformAdmin can now switch between tenant contexts without re-deploying or changing environment config
- **Positive**: PlatformAdmin sees all tenants in the system with member counts, making it easy to navigate multi-tenant setups
- **Positive**: Removed hardcoded `platformAdminTenantId` fallback from `auth.interceptor.ts`, simplifying auth logic
- **Positive**: Sidebar UX is consistent — both Settings and Switch Tenant use `mat-list-item` with `(click)` handlers

- **Neutral**: Backend agent already implemented most of the logic changes; frontend agent only added `AdminService` and sidebar UI

## Related

- Backend decision: `backend-admin-tenants-endpoint.md`
- Frontend history: `2026-04-19 — Platform Admin tenant selector and AdminService`
