import { Component, OnInit, inject } from '@angular/core';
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
  styleUrl: './auth-callback.component.scss'
})
export class AuthCallbackComponent implements OnInit {
  private oidc = inject(OidcSecurityService);
  private authService = inject(AuthService);
  private router = inject(Router);

  ngOnInit(): void {
    // APP_INITIALIZER already called checkAuth(), so we just wait for authentication
    // to be confirmed and then redirect to the home page.
    // The TenantSelectorGuard will handle the multi-tenant redirection logic.
    this.oidc.isAuthenticated$.pipe(take(1)).subscribe({
      next: ({ isAuthenticated }) => {
        if (isAuthenticated) {
          this.router.navigate(['/']);
        } else {
          this.router.navigate(['/login']);
        }
      },
      error: () => this.router.navigate(['/login'])
    });
  }
}
