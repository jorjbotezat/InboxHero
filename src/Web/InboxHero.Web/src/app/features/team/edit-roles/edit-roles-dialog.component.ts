import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { AssignableTenantRole, TeamMember } from '../models/team-member.model';
import { TeamService } from '../team.service';
import { AuthService } from '../../../core/auth/auth.service';
import { NotificationService } from '../../../shared/services/notification.service';

interface RoleOption {
  value: AssignableTenantRole;
  label: string;
  selected: boolean;
}

const ASSIGNABLE_ROLES: ReadonlyArray<Pick<RoleOption, 'value' | 'label'>> = [
  { value: 'CampaignManager', label: 'Campaign Manager' },
  { value: 'TemplateDesigner', label: 'Template Designer' },
  { value: 'ContactManager', label: 'Contact Manager' },
  { value: 'Analyst', label: 'Analyst' },
  { value: 'TenantOwner', label: 'Tenant Owner' }
];

@Component({
  selector: 'app-edit-roles-dialog',
  standalone: true,
  imports: [MatDialogModule, MatButtonModule, MatCheckboxModule],
  templateUrl: './edit-roles-dialog.component.html',
  styleUrl: './edit-roles-dialog.component.scss'
})
export class EditRolesDialogComponent {
  private dialogRef = inject(MatDialogRef<EditRolesDialogComponent>);
  readonly member = inject<TeamMember>(MAT_DIALOG_DATA);
  private teamService = inject(TeamService);
  private authService = inject(AuthService);
  private notifications = inject(NotificationService);

  roleOptions = signal<RoleOption[]>(
    ASSIGNABLE_ROLES.map(role => ({
      ...role,
      selected: this.member.roles.includes(role.value)
    }))
  );
  isSubmitting = signal(false);
  validationError = signal<string | null>(null);
  requestError = signal<string | null>(null);

  selectedRoles = computed<AssignableTenantRole[]>(() =>
    this.roleOptions().filter(role => role.selected).map(role => role.value)
  );

  canSubmit = computed(() => this.selectedRoles().length > 0 && !this.isSubmitting());

  toggleRole(role: RoleOption): void {
    const willBeSelected = !role.selected;
    const selectedCount = this.selectedRoles().length + (willBeSelected ? 1 : -1);
    this.validationError.set(selectedCount === 0 ? 'Select at least one role.' : null);
    this.requestError.set(null);
    this.roleOptions.update(roles =>
      roles.map(option =>
        option.value === role.value ? { ...option, selected: !option.selected } : option
      )
    );
  }

  submit(): void {
    if (this.isSubmitting()) {
      return;
    }

    const roles = this.selectedRoles();
    if (roles.length === 0) {
      this.validationError.set('Select at least one role.');
      return;
    }

    const tenantId = this.authService.currentTenantId();
    if (!tenantId) {
      this.requestError.set('A workspace must be selected before roles can be updated.');
      return;
    }
    const userId = this.member.userId;
    if (!userId) {
      this.requestError.set('Pending invitations cannot have their roles updated.');
      return;
    }

    this.validationError.set(null);
    this.requestError.set(null);
    this.isSubmitting.set(true);
    this.teamService.updateMemberRoles(tenantId, userId, roles).subscribe({
      next: () => {
        this.notifications.success('Member roles updated');
        this.dialogRef.close(true);
      },
      error: () => {
        this.requestError.set('Unable to update member roles. Please try again.');
        this.isSubmitting.set(false);
      }
    });
  }

  cancel(): void {
    if (!this.isSubmitting()) {
      this.dialogRef.close(false);
    }
  }
}
