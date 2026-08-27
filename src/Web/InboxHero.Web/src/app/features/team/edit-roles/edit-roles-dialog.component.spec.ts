import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { of, throwError } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { TeamMember } from '../models/team-member.model';
import { TeamService } from '../team.service';
import { EditRolesDialogComponent } from './edit-roles-dialog.component';

describe('EditRolesDialogComponent', () => {
  let fixture: ComponentFixture<EditRolesDialogComponent>;
  let component: EditRolesDialogComponent;
  let teamService: jasmine.SpyObj<TeamService>;
  let dialogRef: jasmine.SpyObj<MatDialogRef<EditRolesDialogComponent>>;
  let notifications: jasmine.SpyObj<NotificationService>;

  const member: TeamMember = {
    id: 'member-1',
    tenantId: 'tenant-1',
    userId: 'user-1',
    userEmail: 'member@example.com',
    roles: ['Analyst', 'TemplateDesigner'],
    status: 'Active',
    invitationExpiresAt: null
  };

  beforeEach(async () => {
    teamService = jasmine.createSpyObj<TeamService>('TeamService', ['updateMemberRoles']);
    dialogRef = jasmine.createSpyObj<MatDialogRef<EditRolesDialogComponent>>('MatDialogRef', ['close']);
    notifications = jasmine.createSpyObj<NotificationService>('NotificationService', ['success']);

    await TestBed.configureTestingModule({
      imports: [EditRolesDialogComponent],
      providers: [
        { provide: MAT_DIALOG_DATA, useValue: member },
        { provide: MatDialogRef, useValue: dialogRef },
        { provide: TeamService, useValue: teamService },
        { provide: AuthService, useValue: { currentTenantId: () => 'tenant-1' } },
        { provide: NotificationService, useValue: notifications }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(EditRolesDialogComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('pre-selects the member roles and exposes exactly five assignable roles', () => {
    expect(component.roleOptions().map(role => role.value)).toEqual([
      'CampaignManager',
      'TemplateDesigner',
      'ContactManager',
      'Analyst',
      'TenantOwner'
    ]);
    expect(component.selectedRoles()).toEqual(['TemplateDesigner', 'Analyst']);
  });

  it('shows validation feedback when the final selected role is removed', () => {
    component.roleOptions.set([
      { value: 'CampaignManager', label: 'Campaign Manager', selected: true },
      { value: 'TemplateDesigner', label: 'Template Designer', selected: false },
      { value: 'ContactManager', label: 'Contact Manager', selected: false },
      { value: 'Analyst', label: 'Analyst', selected: false },
      { value: 'TenantOwner', label: 'Tenant Owner', selected: false }
    ]);

    component.toggleRole(component.roleOptions()[0]);

    expect(component.canSubmit()).toBeFalse();
    expect(component.validationError()).toBe('Select at least one role.');
  });

  it('submits the selected roles, notifies, and closes on success', () => {
    teamService.updateMemberRoles.and.returnValue(of(void 0));

    component.submit();

    expect(teamService.updateMemberRoles).toHaveBeenCalledWith(
      'tenant-1', 'user-1', ['TemplateDesigner', 'Analyst']
    );
    expect(notifications.success).toHaveBeenCalledWith('Member roles updated');
    expect(dialogRef.close).toHaveBeenCalledWith(true);
  });

  it('keeps the dialog open and displays an error when the update fails', () => {
    teamService.updateMemberRoles.and.returnValue(
      throwError(() => new Error('Request failed'))
    );

    component.submit();

    expect(component.isSubmitting()).toBeFalse();
    expect(component.requestError()).toBe('Unable to update member roles. Please try again.');
    expect(dialogRef.close).not.toHaveBeenCalled();
  });
});
