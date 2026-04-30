import { Component, OnInit, inject, signal, computed } from '@angular/core';
import { CommonModule } from '@angular/common';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatChipsModule } from '@angular/material/chips';
import { MatCardModule } from '@angular/material/card';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TeamService } from '../team.service';
import { TeamMember } from '../models/team-member.model';
import { InviteMemberDialogComponent } from '../invite/invite-member-dialog.component';
import { EditRolesDialogComponent } from '../edit-roles/edit-roles-dialog.component';
import { NotificationService } from '../../../shared/services/notification.service';
import { AuthorizationService } from '../../../core/auth/authorization.service';
import { TenantStateService } from '../../../core/auth/tenant-state.service';

@Component({
  selector: 'app-team-list',
  standalone: true,
  imports: [
    CommonModule,
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatChipsModule,
    MatCardModule,
    MatDialogModule,
    MatProgressSpinnerModule,
    MatTooltipModule
  ],
  templateUrl: './team-list.component.html',
  styleUrl: './team-list.component.scss'
})
export class TeamListComponent implements OnInit {
  private readonly teamService = inject(TeamService);
  private readonly dialog = inject(MatDialog);
  private readonly notifications = inject(NotificationService);
  private readonly authz = inject(AuthorizationService);
  private readonly tenantState = inject(TenantStateService);

  members = signal<TeamMember[]>([]);
  isLoading = signal(true);

  canManageTeam = computed(() => 
    this.authz.isTenantOwner() || this.authz.isPlatformAdmin()
  );

  displayedColumns = computed(() => {
    const columns = ['userEmail', 'roles'];
    if (this.canManageTeam()) {
      columns.push('actions');
    }
    return columns;
  });

  ngOnInit(): void {
    this.loadMembers();
  }

  loadMembers(): void {
    const tenantId = this.tenantState.activeTenantId();
    if (!tenantId) return;

    this.isLoading.set(true);
    this.teamService.getMembers(tenantId).subscribe({
      next: (members: TeamMember[]) => {
        this.members.set(members);
        this.isLoading.set(false);
      },
      error: () => {
        this.notifications.error('Failed to load team members');
        this.isLoading.set(false);
      }
    });
  }

  openInviteDialog(): void {
    const dialogRef = this.dialog.open(InviteMemberDialogComponent, {
      width: '500px'
    });

    dialogRef.afterClosed().subscribe(result => {
      if (result) {
        this.loadMembers();
      }
    });
  }

  openEditRolesDialog(member: TeamMember): void {
    const dialogRef = this.dialog.open(EditRolesDialogComponent, {
      width: '500px',
      data: { member }
    });

    dialogRef.afterClosed().subscribe(result => {
      if (result) {
        this.loadMembers();
      }
    });
  }

  removeMember(member: TeamMember): void {
    const tenantId = this.tenantState.activeTenantId();
    if (!tenantId) return;

    if (confirm(`Are you sure you want to remove ${member.userEmail} from the team?`)) {
      this.teamService.removeMember(tenantId, member.userId).subscribe({
        next: () => {
          this.notifications.success('Member removed successfully');
          this.loadMembers();
        },
        error: () => {
          this.notifications.error('Failed to remove member');
        }
      });
    }
  }
}
