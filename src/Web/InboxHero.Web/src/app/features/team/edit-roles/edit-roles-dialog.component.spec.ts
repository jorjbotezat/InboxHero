import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MatDialogRef, MAT_DIALOG_DATA } from '@angular/material/dialog';
import { of } from 'rxjs';
import { EditRolesDialogComponent, EditRolesDialogData } from './edit-roles-dialog.component';
import { TeamService } from '../team.service';
import { NotificationService } from '../../../shared/services/notification.service';

describe('EditRolesDialogComponent', () => {
  let component: EditRolesDialogComponent;
  let fixture: ComponentFixture<EditRolesDialogComponent>;
  let teamServiceSpy: jasmine.SpyObj<TeamService>;
  let notificationsSpy: jasmine.SpyObj<NotificationService>;
  let dialogRefSpy: jasmine.SpyObj<MatDialogRef<EditRolesDialogComponent>>;

  const mockTenantId = '08fa3a83-ceec-411c-90f8-fff7b98f27af';
  const mockDialogData: EditRolesDialogData = {
    tenantId: mockTenantId,
    member: {
      id: 'membership-123',
      tenantId: mockTenantId,
      userId: 'user-456',
      userEmail: 'member@example.com',
      roles: ['CampaignManager', 'TemplateDesigner']
    }
  };

  beforeEach(async () => {
    teamServiceSpy = jasmine.createSpyObj('TeamService', ['updateMemberRoles']);
    notificationsSpy = jasmine.createSpyObj('NotificationService', ['success', 'error']);
    dialogRefSpy = jasmine.createSpyObj('MatDialogRef', ['close']);

    teamServiceSpy.updateMemberRoles.and.returnValue(of({
      tenantId: mockTenantId,
      userId: 'user-456',
      roles: ['CampaignManager', 'Analyst']
    }));

    await TestBed.configureTestingModule({
      imports: [EditRolesDialogComponent],
      providers: [
        { provide: TeamService, useValue: teamServiceSpy },
        { provide: NotificationService, useValue: notificationsSpy },
        { provide: MatDialogRef, useValue: dialogRefSpy },
        { provide: MAT_DIALOG_DATA, useValue: mockDialogData }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(EditRolesDialogComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('should create and initialize selected roles from member data', () => {
    expect(component).toBeTruthy();
    expect(component.selectedRoles()).toEqual(['CampaignManager', 'TemplateDesigner']);
  });

  it('should display member email in the dialog header', () => {
    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.querySelector('.member-email')?.textContent).toContain('member@example.com');
  });

  it('should toggle role selection when role item is clicked', () => {
    const analystRole = component.roleOptions().find(r => r.value === 'Analyst');
    expect(analystRole?.selected).toBeFalse();

    component.toggleRole(analystRole!);
    fixture.detectChanges();

    expect(component.selectedRoles()).toContain('Analyst');
  });

  it('should prevent submission when no roles are selected', () => {
    for (const role of component.roleOptions()) {
      if (role.selected) {
        component.toggleRole(role);
      }
    }
    fixture.detectChanges();

    expect(component.selectedRoles().length).toBe(0);
    expect(component.canSubmit()).toBeFalse();
  });

  it('should submit updated roles and close dialog on success', () => {
    // Add Analyst role
    const analystRole = component.roleOptions().find(r => r.value === 'Analyst')!;
    component.toggleRole(analystRole);

    component.submit();

    expect(teamServiceSpy.updateMemberRoles).toHaveBeenCalledWith(
      mockTenantId,
      'user-456',
      ['CampaignManager', 'TemplateDesigner', 'Analyst']
    );
    expect(notificationsSpy.success).toHaveBeenCalledWith('Member roles updated successfully');
    expect(dialogRefSpy.close).toHaveBeenCalledWith(true);
  });

  it('should close dialog with false when canceled', () => {
    component.cancel();
    expect(dialogRefSpy.close).toHaveBeenCalledWith(false);
  });
});
