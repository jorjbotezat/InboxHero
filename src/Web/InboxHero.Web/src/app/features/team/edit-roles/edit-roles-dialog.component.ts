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

interface RoleOption {
  value: string;
  label: string;
  selected: boolean;
}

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

  roleOptions = signal<RoleOption[]>([
    { value: 'CampaignManager', label: 'Campaign Manager', selected: this.member.roles.includes('CampaignManager') },
    { value: 'TemplateDesigner', label: 'Template Designer', selected: this.member.roles.includes('TemplateDesigner') },
    { value: 'ContactManager', label: 'Contact Manager', selected: this.member.roles.includes('ContactManager') },
    { value: 'Analyst', label: 'Analyst', selected: this.member.roles.includes('Analyst') },
    { value: 'TenantOwner', label: 'Tenant Owner', selected: this.member.roles.includes('TenantOwner') }
  ]);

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
