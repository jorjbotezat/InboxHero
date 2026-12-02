import { Component, OnInit, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { Router } from '@angular/router';
import { MatCardModule } from '@angular/material/card';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatChipsModule } from '@angular/material/chips';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatBadgeModule } from '@angular/material/badge';
import { AuthService, MembershipClaim } from '../../../core/auth/auth.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { AdminService, TenantSummary } from '../../../core/services/admin.service';

@Component({
  selector: 'app-tenant-selector',
  standalone: true,
  imports: [
    MatCardModule,
    MatButtonModule,
    MatIconModule,
    MatChipsModule,
    MatProgressSpinnerModule,
    MatBadgeModule
  ],
  templateUrl: './tenant-selector.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './tenant-selector.component.scss'
})
export class TenantSelectorComponent implements OnInit {
  private authService = inject(AuthService);
  private adminService = inject(AdminService);
  private router = inject(Router);
  private notifications = inject(NotificationService);

  memberships = signal<MembershipClaim[]>([]);
  adminTenants = signal<TenantSummary[]>([]);
  isPlatformAdmin = signal(false);
  isLoading = signal(false);
  selectedTenantId = signal<string | null>(null);

  ngOnInit(): void {
    const isPlatformAdmin = this.authService.hasRole('PlatformAdmin');
    this.isPlatformAdmin.set(isPlatformAdmin);

    if (isPlatformAdmin) {
      // Platform admin flow: fetch all tenants from API
      this.isLoading.set(true);
      this.adminService.getAllTenants().subscribe({
        next: tenants => {
          this.adminTenants.set(tenants);
          this.isLoading.set(false);
          
          if (tenants.length === 0) {
            this.notifications.error('No tenants available in the system.');
          }
        },
        error: () => {
          this.isLoading.set(false);
          this.notifications.error('Failed to load tenants. Please try again.');
        }
      });
    } else {
      // Regular user flow: use JWT-based memberships
      this.memberships.set(this.authService.getMemberships());

      if (this.memberships().length === 0) {
        this.notifications.error('No workspaces available. Please contact your administrator.');
        this.router.navigate(['/login']);
        return;
      }

      // If only one membership, auto-select and redirect
      if (this.memberships().length === 1) {
        this.authService.setCurrentTenantId(this.memberships()[0].tid);
        this.router.navigate(['/dashboard']);
      }
    }
  }

  selectTenant(tenantId: string): void {
    this.selectedTenantId.set(tenantId);
  }

  continue(): void {
    const tenantId = this.selectedTenantId();
    if (tenantId) {
      this.authService.setCurrentTenantId(tenantId);
      this.router.navigate(['/dashboard']);
    }
  }

  abbreviateTenantId(tenantId: string): string {
    return tenantId.length > 12 ? tenantId.substring(0, 8) + '...' : tenantId;
  }
}
