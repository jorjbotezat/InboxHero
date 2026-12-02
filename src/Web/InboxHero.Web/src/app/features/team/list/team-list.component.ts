import { Component, OnInit, inject, signal, DestroyRef, ChangeDetectionStrategy } from '@angular/core';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatChipsModule } from '@angular/material/chips';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatDialog } from '@angular/material/dialog';
import { DatePipe } from '@angular/common';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TeamService } from '../team.service';
import { TeamMember, TeamInvitation, GetMembersResponse } from '../models/team-member.model';
import { AuthService } from '../../../core/auth/auth.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { InviteMemberDialogComponent } from '../invite/invite-member-dialog.component';
import { EditRolesDialogComponent, EditRolesDialogData } from '../edit-roles/edit-roles-dialog.component';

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
    MatTooltipModule,
    DatePipe
  ],
  templateUrl: './team-list.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './team-list.component.scss'
})
export class TeamListComponent implements OnInit {
  private teamService = inject(TeamService);
  private authService = inject(AuthService);
  private dialog = inject(MatDialog);
  private notifications = inject(NotificationService);
  private destroyRef = inject(DestroyRef);

  members = signal<TeamMember[]>([]);
  invitations = signal<TeamInvitation[]>([]);
  isLoading = signal(false);
  isTenantOwner = signal(false);
  canManageTeam = signal(false);

  displayedColumns = ['userEmail', 'roles', 'actions'];
  invitationColumns = ['inviteeEmail', 'roles', 'expiresAt', 'status', 'actions'];

  ngOnInit(): void {
    const isOwner = this.authService.hasRole('TenantOwner');
    const isAdmin = this.authService.hasRole('PlatformAdmin');
    const canManage = isOwner || isAdmin;

    this.isTenantOwner.set(isOwner);
    this.canManageTeam.set(canManage);

    if (canManage) {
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
        next: (response: GetMembersResponse) => {
          this.members.set(response.members ?? []);
          this.invitations.set(response.invitations ?? []);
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
    const tenantId = this.authService.currentTenantId();
    if (!tenantId) return;

    const dialogRef = this.dialog.open(EditRolesDialogComponent, {
      width: '520px',
      data: {
        member,
        tenantId
      } as EditRolesDialogData
    });

    dialogRef.afterClosed().subscribe(result => {
      if (result) {
        this.loadMembers();
      }
    });
  }

  removeMember(member: TeamMember): void {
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

        this.teamService.removeMember(tenantId, member.userId).subscribe({
          next: () => {
            this.loadMembers();
            this.notifications.success('Team member removed');
          },
          error: (err) => {
            const detail = err?.error?.detail || err?.error?.title || 'Failed to remove team member';
            this.notifications.error(detail);
          }
        });
      }
    });
  }

  revokeInvitation(invitation: TeamInvitation): void {
    const dialogRef = this.dialog.open(ConfirmDialogComponent, {
      width: '400px',
      data: {
        title: 'Revoke Invitation',
        message: `Are you sure you want to revoke the invitation for "${invitation.inviteeEmail}"?`,
        confirmText: 'Revoke',
        confirmColor: 'warn'
      } as ConfirmDialogData
    });

    dialogRef.afterClosed().subscribe(confirmed => {
      if (confirmed) {
        const tenantId = this.authService.currentTenantId();
        if (!tenantId) return;

        this.teamService.revokeInvitation(tenantId, invitation.id).subscribe({
          next: () => {
            this.loadMembers();
            this.notifications.success('Invitation revoked');
          },
          error: (err) => {
            const detail = err?.error?.detail || err?.error?.title || 'Failed to revoke invitation';
            this.notifications.error(detail);
          }
        });
      }
    });
  }
}
