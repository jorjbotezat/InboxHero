import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { NoopAnimationsModule } from '@angular/platform-browser/animations';
import { of } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { EditRolesDialogComponent } from '../edit-roles/edit-roles-dialog.component';
import { TeamMember } from '../models/team-member.model';
import { TeamService } from '../team.service';
import { TeamListComponent } from './team-list.component';

describe('TeamListComponent', () => {
  let fixture: ComponentFixture<TeamListComponent>;
  let component: TeamListComponent;
  let teamService: jasmine.SpyObj<TeamService>;
  let dialog: jasmine.SpyObj<MatDialog>;

  const member: TeamMember = {
    id: 'member-1',
    tenantId: 'tenant-1',
    userId: 'user-1',
    userEmail: 'member@example.com',
    roles: ['Analyst'],
    status: 'Active',
    invitationExpiresAt: null
  };

  beforeEach(async () => {
    teamService = jasmine.createSpyObj<TeamService>('TeamService', ['getMembers', 'removeMember']);
    dialog = jasmine.createSpyObj<MatDialog>('MatDialog', ['open']);
    teamService.getMembers.and.returnValue(of([member]));

    await TestBed.configureTestingModule({
      imports: [TeamListComponent, NoopAnimationsModule],
      providers: [
        { provide: TeamService, useValue: teamService },
        {
          provide: AuthService,
          useValue: {
            hasRole: (role: string) => role === 'PlatformAdmin',
            currentTenantId: () => 'tenant-1'
          }
        },
        { provide: MatDialog, useValue: dialog },
        { provide: NotificationService, useValue: jasmine.createSpyObj('NotificationService', ['success']) }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(TeamListComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('allows PlatformAdmin users to manage team members', () => {
    expect(component.canManageTeam()).toBeTrue();
    expect(teamService.getMembers).toHaveBeenCalledWith('tenant-1');
  });

  it('opens the edit dialog and refreshes only after a successful dialog result', () => {
    dialog.open.and.returnValue({
      afterClosed: () => of(true)
    } as never);

    component.openEditRolesDialog(member);

    expect(dialog.open).toHaveBeenCalledWith(EditRolesDialogComponent, {
      width: '500px',
      data: member
    });
    expect(teamService.getMembers).toHaveBeenCalledTimes(2);
  });

  it('does not refresh when the edit dialog is cancelled', () => {
    dialog.open.and.returnValue({
      afterClosed: () => of(false)
    } as never);

    component.openEditRolesDialog(member);

    expect(teamService.getMembers).toHaveBeenCalledTimes(1);
  });
});
