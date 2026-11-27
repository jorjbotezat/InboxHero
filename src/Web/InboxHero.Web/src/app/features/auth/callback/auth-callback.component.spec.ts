import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { OidcSecurityService } from 'angular-auth-oidc-client';
import { of } from 'rxjs';
import { AuthCallbackComponent } from './auth-callback.component';
import { AuthService } from '../../../core/auth/auth.service';

describe('AuthCallbackComponent', () => {
  it('returns an authenticated invitee to the pending invitation', () => {
    const router = {
      navigate: vi.fn().mockResolvedValue(true),
      navigateByUrl: vi.fn().mockResolvedValue(true)
    };
    const authService = {
      consumePostLoginReturnUrl: vi.fn().mockReturnValue(
        '/auth/accept-invitation?token=raw-invitation-token'
      ),
      hasRole: vi.fn().mockReturnValue(false),
      getMemberships: vi.fn().mockReturnValue([])
    };
    const oidc = {
      isAuthenticated$: of({ isAuthenticated: true, allConfigsAuthenticated: [] })
    };

    TestBed.configureTestingModule({
      imports: [AuthCallbackComponent],
      providers: [
        { provide: Router, useValue: router },
        { provide: AuthService, useValue: authService },
        { provide: OidcSecurityService, useValue: oidc }
      ]
    });

    const fixture = TestBed.createComponent(AuthCallbackComponent);
    fixture.detectChanges();

    expect(router.navigateByUrl).toHaveBeenCalledWith(
      '/auth/accept-invitation?token=raw-invitation-token'
    );
    expect(router.navigate).not.toHaveBeenCalled();
  });
});
