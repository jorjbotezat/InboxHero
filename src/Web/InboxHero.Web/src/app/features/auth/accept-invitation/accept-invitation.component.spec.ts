import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { NoopAnimationsModule } from '@angular/platform-browser/animations';
import { of, throwError } from 'rxjs';
import { NotificationService } from '../../../shared/services/notification.service';
import { InvitationService } from '../invitation.service';
import { AcceptInvitationComponent } from './accept-invitation.component';

describe('AcceptInvitationComponent', () => {
  let fixture: ComponentFixture<AcceptInvitationComponent>;
  let component: AcceptInvitationComponent;
  let invitationService: jasmine.SpyObj<InvitationService>;
  let router: jasmine.SpyObj<Router>;

  beforeEach(async () => {
    invitationService = jasmine.createSpyObj<InvitationService>('InvitationService', ['acceptInvitation']);
    router = jasmine.createSpyObj<Router>('Router', ['navigate']);

    await TestBed.configureTestingModule({
      imports: [AcceptInvitationComponent, NoopAnimationsModule],
      providers: [
        {
          provide: ActivatedRoute,
          useValue: { queryParamMap: of(convertToParamMap({ token: 'invitation-token' })) }
        },
        { provide: InvitationService, useValue: invitationService },
        { provide: Router, useValue: router },
        {
          provide: NotificationService,
          useValue: jasmine.createSpyObj<NotificationService>('NotificationService', ['success'])
        }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(AcceptInvitationComponent);
    component = fixture.componentInstance;
  });

  it('retains the invitation token from the public route query parameter', () => {
    fixture.detectChanges();

    expect(component.token()).toBe('invitation-token');
  });

  it('accepts the retained token without navigating to login', () => {
    invitationService.acceptInvitation.and.returnValue(of(undefined));
    fixture.detectChanges();

    component.accept();

    expect(invitationService.acceptInvitation).toHaveBeenCalledWith('invitation-token');
    expect(component.isAccepted()).toBeTrue();
    expect(router.navigate).not.toHaveBeenCalled();
  });

  it('displays the server problem detail and keeps the token when acceptance fails', () => {
    invitationService.acceptInvitation.and.returnValue(
      throwError(() => new HttpErrorResponse({
        status: 409,
        error: { detail: 'This invitation was withdrawn by its workspace owner.' }
      }))
    );
    fixture.detectChanges();

    component.accept();
    fixture.detectChanges();

    expect(component.token()).toBe('invitation-token');
    expect(component.hasAcceptanceError()).toBeTrue();
    expect(component.acceptanceErrorMessage())
      .toBe('This invitation was withdrawn by its workspace owner.');
    expect(fixture.nativeElement.querySelector('.error-message').textContent)
      .toContain('This invitation was withdrawn by its workspace owner.');
    expect(router.navigate).not.toHaveBeenCalled();
  });

  it('displays a neutral recovery message when no server problem detail is available', () => {
    invitationService.acceptInvitation.and.returnValue(
      throwError(() => new HttpErrorResponse({ status: 500, error: {} }))
    );
    fixture.detectChanges();

    component.accept();
    fixture.detectChanges();

    expect(component.acceptanceErrorMessage())
      .toBe('We could not accept this invitation. Please try again or contact your workspace owner for help.');
    expect(fixture.nativeElement.querySelector('.error-message').textContent)
      .not.toContain('expired or already been used');
    expect(router.navigate).not.toHaveBeenCalled();
  });
});
