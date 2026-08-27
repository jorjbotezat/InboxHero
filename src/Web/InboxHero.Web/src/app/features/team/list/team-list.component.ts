import { Component, OnInit, inject, signal, DestroyRef } from '@angular/core';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatChipsModule } from '@angular/material/chips';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatDialog } from '@angular/material/dialog';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TeamService } from '../team.service';
import { TeamMember } from '../models/team-member.model';
import { AuthService } from '../../../core/auth/auth.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { InviteMemberDialogComponent } from '../invite/invite-member-dialog.component';
import { EditRolesDialogComponent } from '../edit-roles/edit-roles-dialog.component';

@Component({
  selector: 'app-team-list',
  standalone: true,
  imports: [
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MatChipsModule,
    MatTooltipModule
  ],
  templateUrl: './team-list.component.html',
  styleUrl: './team-list.component.scss'
})
export class TeamListComponent implements OnInit {
  private teamService = inject(TeamService);
  private authService = inject(AuthService);
  private dialog = inject(MatDialog);
  private notifications = inject(NotificationService);
  private destroyRef = inject(DestroyRef);

  members = signal<TeamMember[]>([]);
  isLoading = signal(false);
  canManageTeam = signal(false);

  displayedColumns = ['userEmail', 'status', 'roles', 'actions'];

  ngOnInit(): void {
    this.canManageTeam.set(
      this.authService.hasRole('TenantOwner') || this.authService.hasRole('PlatformAdmin')
    );
    if (this.canManageTeam()) {
      this.loadMembers();
    }
  }

  loadMembers(): void {
    const tenantId = this.authService.currentTenantId();
    if (!tenantId) return;

    this.isLoading.set(true);
    this.teamService.getMembers(tenantId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (members: TeamMember[]) => {
          this.members.set(members);
          this.isLoading.set(false);
        },
        error: () => {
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
    if (member.status !== 'Active' || !member.userId) {
      return;
    }

    const dialogRef = this.dialog.open(EditRolesDialogComponent, {
      width: '500px',
      data: member
    });

    dialogRef.afterClosed().subscribe(updated => {
      if (updated) {
        this.loadMembers();
      }
    });
  }

  removeMember(member: TeamMember): void {
    if (member.status !== 'Active' || !member.userId) {
      return;
    }
    const userId = member.userId;

    const dialogRef = this.dialog.open(ConfirmDialogComponent, {
      width: '400px',
      data: {
        title: 'Remove Team Member',
        message: `Are you sure you want to remove "${member.userEmail}" from this workspace?`,
        confirmText: 'Remove',
        confirmColor: 'warn'
      } as ConfirmDialogData
    });

    dialogRef.afterClosed().subscribe(confirmed => {
      if (confirmed) {
        const tenantId = this.authService.currentTenantId();
        if (!tenantId) return;

        this.teamService.removeMember(tenantId, userId).subscribe({
          next: () => {
            this.loadMembers();
            this.notifications.success('Team member removed');
          },
          error: () => undefined
        });
      }
    });
  }
}
