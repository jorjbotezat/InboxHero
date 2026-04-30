import { Injectable, inject, signal, computed, effect } from '@angular/core';
import { IdentityService } from './identity.service';

@Injectable({ providedIn: 'root' })
export class TenantStateService {
  private readonly identity = inject(IdentityService);
  private readonly TENANT_STORAGE_KEY = 'currentTenantId';

  // Raw Signal from storage
  private readonly _selectedTenantId = signal<string | null>(sessionStorage.getItem(this.TENANT_STORAGE_KEY));

  // Resolved active tenant (Manual selection OR Auto-select if only one)
  readonly activeTenantId = computed(() => {
    const manualSelection = this._selectedTenantId();
    if (manualSelection) return manualSelection;

    const memberships = this.identity.userContext()?.memberships ?? [];
    if (memberships.length === 1) {
      return memberships[0].tid;
    }

    return null;
  });

  constructor() {
    // Automatically persist the active tenant ID and clear on logout
    effect(() => {
      const tid = this.activeTenantId();
      if (tid) {
        sessionStorage.setItem(this.TENANT_STORAGE_KEY, tid);
      } else if (!this.identity.isAuthenticated()) {
        sessionStorage.removeItem(this.TENANT_STORAGE_KEY);
      }
    });
  }

  setTenantId(tenantId: string | null): void {
    if (tenantId) {
      sessionStorage.setItem(this.TENANT_STORAGE_KEY, tenantId);
    } else {
      sessionStorage.removeItem(this.TENANT_STORAGE_KEY);
    }
    this._selectedTenantId.set(tenantId);
  }

  clearTenant(): void {
    this.setTenantId(null);
  }
}
