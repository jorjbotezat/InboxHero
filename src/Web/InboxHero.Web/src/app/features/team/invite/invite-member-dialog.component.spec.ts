import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MatDialogRef } from '@angular/material/dialog';
import { AuthService } from '../../../core/auth/auth.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { TeamService } from '../team.service';
import { InviteMemberDialogComponent } from './invite-member-dialog.component';

describe('InviteMemberDialogComponent', () => {
  let fixture: ComponentFixture<InviteMemberDialogComponent>;
  let component: InviteMemberDialogComponent;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [InviteMemberDialogComponent],
      providers: [
        {
          provide: MatDialogRef,
          useValue: jasmine.createSpyObj<MatDialogRef<InviteMemberDialogComponent>>('MatDialogRef', ['close'])
        },
        {
          provide: TeamService,
          useValue: jasmine.createSpyObj<TeamService>('TeamService', ['inviteMember'])
        },
        { provide: AuthService, useValue: { currentTenantId: () => 'tenant-1' } },
        { provide: NotificationService, useValue: jasmine.createSpyObj('NotificationService', ['success', 'error']) }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(InviteMemberDialogComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('enables submission when a valid email and role are provided', () => {
    component.form.controls.email.setValue('member@example.com');
    component.toggleRole(component.roleOptions()[0]);

    expect(component.canSubmit()).toBeTrue();
  });
});
