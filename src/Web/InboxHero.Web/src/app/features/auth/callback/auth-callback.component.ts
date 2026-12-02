import { Component, OnInit, inject, ChangeDetectionStrategy } from '@angular/core';
import { Router } from '@angular/router';
import { OidcSecurityService } from 'angular-auth-oidc-client';
import { AuthService } from '../../../core/auth/auth.service';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { take } from 'rxjs';

@Component({
  selector: 'app-auth-callback',
  standalone: true,
  imports: [MatProgressSpinnerModule],
  templateUrl: './auth-callback.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './auth-callback.component.scss'
})
export class AuthCallbackComponent implements OnInit {
  private oidc = inject(OidcSecurityService);
  private authService = inject(AuthService);
  private router = inject(Router);

  ngOnInit(): void {
    // APP_INITIALIZER already called checkAuth(), so just check the current state
    this.oidc.isAuthenticated$.pipe(take(1)).subscribe({
      next: ({ isAuthenticated }) => {
        const isPlatformAdmin = this.authService.hasRole('PlatformAdmin');
        const memberships = this.authService.getMemberships();

        if (isAuthenticated) {
          const postLoginReturnUrl = this.authService.consumePostLoginReturnUrl();

          if (postLoginReturnUrl) {
            this.router.navigateByUrl(postLoginReturnUrl);
            return;
          }

          // PlatformAdmins have no tenant memberships — route them directly to home
          if (isPlatformAdmin) {
            this.router.navigate(['/']);
            return;
          }

          // Check if user needs to select a tenant
          if (memberships.length === 0) {
            // Authenticated but no tenant access — back to login with no-access state
            this.router.navigate(['/login'], { queryParams: { reason: 'no-tenants' } });
          } else if (memberships.length === 1) {
            // Auto-select single tenant and go to dashboard
            this.authService.setCurrentTenantId(memberships[0].tid);
            this.router.navigate(['/']);
          } else if (!this.authService.currentTenantId()) {
            // Multiple tenants, needs selection
            this.router.navigate(['/select-tenant']);
          } else {
            // Tenant already selected
            this.router.navigate(['/']);
          }
        } else {
          this.router.navigate(['/login']);
        }
      },
      error: () => this.router.navigate(['/login'])
    });
  }
}
