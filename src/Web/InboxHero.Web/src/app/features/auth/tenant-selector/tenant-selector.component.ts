import { Component, OnInit, inject, signal, computed } from '@angular/core';
import { Router } from '@angular/router';
import { CommonModule } from '@angular/common';
import { MatCardModule } from '@angular/material/card';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatListModule } from '@angular/material/list';
import { MatChipsModule } from '@angular/material/chips';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { IdentityService } from '../../../core/auth/identity.service';
import { TenantStateService } from '../../../core/auth/tenant-state.service';
import { AuthorizationService } from '../../../core/auth/authorization.service';
import { AdminService, TenantSummary } from '../../../core/services/admin.service';

@Component({
  selector: 'app-tenant-selector',
  standalone: true,
  imports: [
    CommonModule,
    MatCardModule,
    MatButtonModule,
    MatIconModule,
    MatListModule,
    MatChipsModule,
    MatProgressSpinnerModule
  ],
  templateUrl: './tenant-selector.component.html',
  styleUrl: './tenant-selector.component.scss'
})
export class TenantSelectorComponent implements OnInit {
  private readonly identity = inject(IdentityService);
  private readonly tenantState = inject(TenantStateService);
  private readonly authz = inject(AuthorizationService);
  private readonly adminService = inject(AdminService);
  private readonly router = inject(Router);

  isLoading = signal(false);
  memberships = computed(() => this.identity.userContext()?.memberships ?? []);
  isPlatformAdmin = this.authz.isPlatformAdmin;
  selectedTenantId = this.tenantState.activeTenantId;
  adminTenants = signal<TenantSummary[]>([]);

  ngOnInit(): void {
    if (this.isPlatformAdmin()) {
      this.loadAllTenants();
    } else if (this.memberships().length === 1) {
      this.router.navigate(['/dashboard']);
    }
  }

  loadAllTenants(): void {
    this.isLoading.set(true);
    this.adminService.getAllTenants().subscribe({
      next: (tenants: TenantSummary[]) => {
        this.adminTenants.set(tenants);
        this.isLoading.set(false);
      },
      error: () => {
        this.isLoading.set(false);
      }
    });
  }

  selectTenant(tenantId: string): void {
    this.tenantState.setTenantId(tenantId);
  }

  continue(): void {
    if (this.selectedTenantId()) {
      this.router.navigate(['/dashboard']);
    }
  }

  abbreviateTenantId(tenantId: string): string {
    return tenantId.length > 12 ? tenantId.substring(0, 8) + '...' : tenantId;
  }
}
