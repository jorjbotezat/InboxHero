import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { OidcSecurityService } from 'angular-auth-oidc-client';
import { of } from 'rxjs';
import { AuthCallbackComponent } from './auth-callback.component';
import { AuthService } from '../../../core/auth/auth.service';

describe('AuthCallbackComponent', () => {
  it('returns an authenticated invitee to the pending invitation', () => {
    const router = jasmine.createSpyObj<Router>('Router', ['navigate', 'navigateByUrl']);
    const authService = jasmine.createSpyObj<AuthService>('AuthService', [
      'consumePostLoginReturnUrl',
      'hasRole',
      'getMemberships'
    ]);
    const oidc = jasmine.createSpyObj<OidcSecurityService>('OidcSecurityService', [], {
      isAuthenticated$: of({ isAuthenticated: true, allConfigsAuthenticated: [] })
    });

    authService.consumePostLoginReturnUrl.and.returnValue(
      '/auth/accept-invitation?token=raw-invitation-token'
    );
    authService.hasRole.and.returnValue(false);
    authService.getMemberships.and.returnValue([]);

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
