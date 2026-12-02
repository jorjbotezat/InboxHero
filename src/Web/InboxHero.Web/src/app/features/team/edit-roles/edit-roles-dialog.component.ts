import { Component, inject, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { MatDialogModule, MatDialogRef, MAT_DIALOG_DATA } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { TeamService } from '../team.service';
import { TeamMember } from '../models/team-member.model';
import { NotificationService } from '../../../shared/services/notification.service';

export interface EditRolesDialogData {
  member: TeamMember;
  tenantId: string;
}

interface RoleOption {
  value: string;
  label: string;
  description: string;
  selected: boolean;
}

@Component({
  selector: 'app-edit-roles-dialog',
  standalone: true,
  imports: [
    MatDialogModule,
    MatButtonModule,
    MatCheckboxModule,
    MatIconModule,
    MatProgressSpinnerModule
  ],
  templateUrl: './edit-roles-dialog.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './edit-roles-dialog.component.scss'
})
export class EditRolesDialogComponent {
  private dialogRef = inject(MatDialogRef<EditRolesDialogComponent>);
  readonly data = inject<EditRolesDialogData>(MAT_DIALOG_DATA);
  private teamService = inject(TeamService);
  private notifications = inject(NotificationService);

  isSubmitting = signal(false);

  roleOptions = signal<RoleOption[]>([
    {
      value: 'TenantOwner',
      label: 'Tenant Owner',
      description: 'Full administrative access to manage workspace, team members, and settings',
      selected: this.hasRole('TenantOwner')
    },
    {
      value: 'CampaignManager',
      label: 'Campaign Manager',
      description: 'Create, edit, schedule, and launch email marketing campaigns',
      selected: this.hasRole('CampaignManager')
    },
    {
      value: 'TemplateDesigner',
      label: 'Template Designer',
      description: 'Create and edit email templates using the visual designer',
      selected: this.hasRole('TemplateDesigner')
    },
    {
      value: 'ContactManager',
      label: 'Contact Manager',
      description: 'Manage contacts, audiences, lists, and segments',
      selected: this.hasRole('ContactManager')
    },
    {
      value: 'Analyst',
      label: 'Analyst',
      description: 'View campaign analytics, reports, metrics, and deliverability stats',
      selected: this.hasRole('Analyst')
    }
  ]);

  selectedRoles = computed(() =>
    this.roleOptions().filter(r => r.selected).map(r => r.value)
  );

  canSubmit = computed(() =>
    this.selectedRoles().length > 0 && !this.isSubmitting()
  );

  private hasRole(role: string): boolean {
    return this.data.member.roles.some(
      r => r.toLowerCase() === role.toLowerCase()
    );
  }

  toggleRole(role: RoleOption): void {
    this.roleOptions.update(roles =>
      roles.map(r => r.value === role.value ? { ...r, selected: !r.selected } : r)
    );
  }

  submit(): void {
    if (!this.canSubmit()) return;

    this.isSubmitting.set(true);
    const roles = this.selectedRoles();

    this.teamService.updateMemberRoles(this.data.tenantId, this.data.member.userId, roles)
      .subscribe({
        next: () => {
          this.notifications.success('Member roles updated successfully');
          this.dialogRef.close(true);
        },
        error: (err) => {
          this.isSubmitting.set(false);
          const detail = err?.error?.detail || 'Failed to update member roles';
          this.notifications.error(detail);
        }
      });
  }

  cancel(): void {
    this.dialogRef.close(false);
  }
}
