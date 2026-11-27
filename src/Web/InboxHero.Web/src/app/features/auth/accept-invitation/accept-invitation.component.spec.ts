import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router } from '@angular/router';
import { RouterTestingModule } from '@angular/router/testing';
import { Observable, of, throwError } from 'rxjs';
import { By } from '@angular/platform-browser';
import { AcceptInvitationComponent } from './accept-invitation.component';
import { AcceptInvitationService } from './accept-invitation.service';
import { AuthService } from '../../../core/auth/auth.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { InvitationPreviewResponse, AcceptInvitationResponse } from './models/invitation.model';

describe('AcceptInvitationComponent', () => {
  let component: AcceptInvitationComponent;
  let fixture: ComponentFixture<AcceptInvitationComponent>;
  let invitationServiceSpy: {
    getPreview: ReturnType<typeof vi.fn>;
    startHostedPasswordSetup: ReturnType<typeof vi.fn>;
    acceptInvitation: ReturnType<typeof vi.fn>;
  };
  let authServiceSpy: {
    login: ReturnType<typeof vi.fn>;
    forceRefresh: ReturnType<typeof vi.fn>;
    setCurrentTenantId: ReturnType<typeof vi.fn>;
    isAuthenticated$: Observable<boolean>;
  };
  let notificationsSpy: {
    success: ReturnType<typeof vi.fn>;
    error: ReturnType<typeof vi.fn>;
    info: ReturnType<typeof vi.fn>;
    warning: ReturnType<typeof vi.fn>;
  };
  let router: Router;

  const mockToken = 'raw-test-token-123456';
  const mockTenantId = '08fa3a83-ceec-411c-90f8-fff7b98f27af';

  const mockPreviewResponse: InvitationPreviewResponse = {
    tenantName: 'Acme Corp',
    inviteeEmail: 'invitee@example.com',
    roles: ['CampaignManager', 'TemplateDesigner'],
    expiresAt: new Date(Date.now() + 86400000).toISOString(),
    requiresPasswordSetup: true
  };

  const mockAcceptResponse: AcceptInvitationResponse = {
    tenantId: mockTenantId,
    roles: ['CampaignManager', 'TemplateDesigner']
  };

  async function createComponentWithParams(queryParams: Record<string, string>): Promise<void> {
    TestBed.resetTestingModule();

    invitationServiceSpy = {
      getPreview: vi.fn().mockReturnValue(of(mockPreviewResponse)),
      startHostedPasswordSetup: vi.fn().mockReturnValue(of({
        message: 'Password setup instructions sent',
        expiresAt: mockPreviewResponse.expiresAt
      })),
      acceptInvitation: vi.fn().mockReturnValue(of(mockAcceptResponse))
    };

    authServiceSpy = {
      login: vi.fn(),
      forceRefresh: vi.fn().mockReturnValue(of({} as any)),
      setCurrentTenantId: vi.fn(),
      isAuthenticated$: of(false)
    };

    notificationsSpy = {
      success: vi.fn(),
      error: vi.fn(),
      info: vi.fn(),
      warning: vi.fn()
    };

    await TestBed.configureTestingModule({
      imports: [AcceptInvitationComponent, RouterTestingModule],
      providers: [
        { provide: AcceptInvitationService, useValue: invitationServiceSpy },
        { provide: AuthService, useValue: authServiceSpy },
        { provide: NotificationService, useValue: notificationsSpy },
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: {
              queryParamMap: {
                get: (key: string) => queryParams[key] ?? null
              }
            }
          }
        }
      ]
    }).compileComponents();

    router = TestBed.inject(Router);
    vi.spyOn(router, 'navigate').mockResolvedValue(true);

    fixture = TestBed.createComponent(AcceptInvitationComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  }

  describe('Preview & State 1: Requires Password Setup', () => {
    beforeEach(async () => {
      await createComponentWithParams({ token: mockToken });
    });

    it('should load preview and render workspace name, email, and role chips', () => {
      expect(invitationServiceSpy.getPreview).toHaveBeenCalledWith(mockToken);
      const compiled = fixture.nativeElement as HTMLElement;
      expect(compiled.querySelector('.workspace-name')?.textContent).toContain('Acme Corp');
      expect(compiled.textContent).toContain('invitee@example.com');
      expect(compiled.textContent).toContain('CampaignManager');
      expect(compiled.textContent).toContain('TemplateDesigner');
    });

    it('should show Set Up Password button and trigger password setup flow on click', () => {
      const button = fixture.debugElement.query(By.css('.action-btn'));
      expect(button.nativeElement.textContent).toContain('Set Up Password');

      button.nativeElement.click();
      fixture.detectChanges();

      expect(invitationServiceSpy.startHostedPasswordSetup).toHaveBeenCalledWith(mockToken);
      expect(notificationsSpy.success).toHaveBeenCalledWith('Password setup instructions sent');
      expect(component.passwordSetupSent()).toBe(true);
    });
  });

  describe('State 2: Existing user & unauthenticated', () => {
    beforeEach(async () => {
      await createComponentWithParams({ token: mockToken });
      component.preview.set({
        ...mockPreviewResponse,
        requiresPasswordSetup: false
      });
      component.isAuthenticated.set(false);
      fixture.detectChanges();
    });

    it('should show Sign in with Keycloak button and trigger login on click', () => {
      const button = fixture.debugElement.query(By.css('.action-btn'));
      expect(button.nativeElement.textContent).toContain('Sign in with Keycloak');

      button.nativeElement.click();
      expect(authServiceSpy.login).toHaveBeenCalledWith(
        `/auth/accept-invitation?token=${mockToken}`
      );
    });
  });

  describe('State 3: Authenticated user accepting invitation', () => {
    beforeEach(async () => {
      await createComponentWithParams({ token: mockToken });
      component.preview.set({
        ...mockPreviewResponse,
        requiresPasswordSetup: false
      });
      component.isAuthenticated.set(true);
      fixture.detectChanges();
    });

    it('should show Accept & Join Workspace button and complete acceptance', () => {
      const button = fixture.debugElement.query(By.css('.action-btn'));
      expect(button.nativeElement.textContent).toContain('Accept & Join Workspace');

      button.nativeElement.click();
      fixture.detectChanges();

      expect(invitationServiceSpy.acceptInvitation).toHaveBeenCalledWith({
        token: mockToken,
        completionToken: null
      });
      expect(authServiceSpy.setCurrentTenantId).toHaveBeenCalledWith(mockTenantId);
      expect(authServiceSpy.forceRefresh).toHaveBeenCalled();
      expect(router.navigate).toHaveBeenCalledWith(['/dashboard']);
    });
  });

  describe('State 3: Keycloak password setup completion callback (completionToken & complete=true)', () => {
    it('should automatically finalize acceptance when completionToken and complete=true are present', async () => {
      await createComponentWithParams({
        completionToken: 'completion-token-xyz',
        complete: 'true'
      });

      expect(invitationServiceSpy.acceptInvitation).toHaveBeenCalledWith({
        token: null,
        completionToken: 'completion-token-xyz'
      });
      expect(authServiceSpy.setCurrentTenantId).toHaveBeenCalledWith(mockTenantId);
      expect(authServiceSpy.forceRefresh).toHaveBeenCalled();
      expect(router.navigate).toHaveBeenCalledWith(['/dashboard']);
    });
  });

  describe('Error handling', () => {
    it('should display error message if getPreview fails', async () => {
      await createComponentWithParams({ token: 'bad-token' });
      invitationServiceSpy.getPreview.mockReturnValue(throwError(() => ({
        error: { detail: 'Invitation not found or has expired.' }
      })));

      component.loadPreview('bad-token');
      fixture.detectChanges();

      expect(component.errorMessage()).toContain('Invitation not found or has expired.');
      const compiled = fixture.nativeElement as HTMLElement;
      expect(compiled.querySelector('.error-state')).toBeTruthy();
    });
  });
});
