import { Component, inject, signal, computed } from '@angular/core';
import { MatDialogModule, MatDialogRef, MAT_DIALOG_DATA } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { TeamService } from '../team.service';
import { AuthService } from '../../../core/auth/auth.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { TeamMember } from '../models/team-member.model';
import { ROLE_OPTIONS, RoleOption } from '../team-roles';

@Component({
  selector: 'app-edit-roles-dialog',
  standalone: true,
  imports: [MatDialogModule, MatButtonModule, MatCheckboxModule, MatIconModule, MatProgressSpinnerModule],
  templateUrl: './edit-roles-dialog.component.html',
  styleUrl: './edit-roles-dialog.component.scss'
})
export class EditRolesDialogComponent {
  private dialogRef = inject(MatDialogRef<EditRolesDialogComponent>);
  private teamService = inject(TeamService);
  private authService = inject(AuthService);
  private notifications = inject(NotificationService);
  member = inject<TeamMember>(MAT_DIALOG_DATA);

  roleOptions = signal(
    ROLE_OPTIONS.map(r => ({ ...r, selected: this.member.roles.includes(r.value) }))
  );

  isSubmitting = signal(false);

  selectedRoles = computed(() =>
    this.roleOptions().filter(r => r.selected).map(r => r.value)
  );

  toggleRole(role: RoleOption): void {
    this.roleOptions.update(roles =>
      roles.map(r => r.value === role.value ? { ...r, selected: !r.selected } : r)
    );
  }

  save(): void {
    const tenantId = this.authService.currentTenantId();
    if (!tenantId) return;

    this.isSubmitting.set(true);
    this.teamService.updateMemberRoles(tenantId, this.member.userId, this.selectedRoles()).subscribe({
      next: () => {
        this.notifications.success('Roles updated successfully');
        this.dialogRef.close(true);
      },
      error: () => {
        this.isSubmitting.set(false);
      }
    });
  }

  cancel(): void {
    this.dialogRef.close(false);
  }
}
