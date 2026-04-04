import { Component, OnInit, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { MatCardModule } from '@angular/material/card';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatChipsModule } from '@angular/material/chips';
import { AuthService } from '../../../core/auth/auth.service';

interface MembershipClaim {
  tid: string;
  roles: string[];
}

@Component({
  selector: 'app-tenant-selector',
  standalone: true,
  imports: [MatCardModule, MatButtonModule, MatIconModule, MatChipsModule],
  templateUrl: './tenant-selector.component.html',
  styleUrl: './tenant-selector.component.scss'
})
export class TenantSelectorComponent implements OnInit {
  private authService = inject(AuthService);
  private router = inject(Router);

  memberships = signal<MembershipClaim[]>([]);
  selectedTenantId = signal<string | null>(null);

  ngOnInit(): void {
    this.memberships.set(this.authService.getMemberships());
    
    // If only one membership, auto-select and redirect
    if (this.memberships().length === 1) {
      this.authService.setCurrentTenantId(this.memberships()[0].tid);
      this.router.navigate(['/dashboard']);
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
}
