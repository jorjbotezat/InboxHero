import { Component, inject, signal, computed } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ReactiveFormsModule } from '@angular/forms';
import { MatDialogModule, MatDialogRef, MAT_DIALOG_DATA } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { TeamService } from '../team.service';
import { TeamMember } from '../models/team-member.model';
import { NotificationService } from '../../../shared/services/notification.service';
import { TenantStateService } from '../../../core/auth/tenant-state.service';

interface RoleOption {
  value: string;
  label: string;
  selected: boolean;
}

@Component({
  selector: 'app-edit-roles-dialog',
  standalone: true,
  imports: [
    CommonModule,
    ReactiveFormsModule,
    MatDialogModule,
    MatButtonModule,
    MatIconModule,
    MatCheckboxModule,
    MatProgressSpinnerModule
  ],
  templateUrl: './edit-roles-dialog.component.html',
  styleUrl: './edit-roles-dialog.component.scss'
})
export class EditRolesDialogComponent {
  private readonly teamService = inject(TeamService);
  private readonly dialogRef = inject(MatDialogRef<EditRolesDialogComponent>);
  private readonly data = inject<{ member: TeamMember }>(MAT_DIALOG_DATA);
  private readonly notifications = inject(NotificationService);
  private readonly tenantState = inject(TenantStateService);

  isSubmitting = signal(false);
  member = this.data.member;

  roleOptions = signal<RoleOption[]>([
    { value: 'TenantOwner', label: 'Tenant Owner', selected: false },
    { value: 'CampaignManager', label: 'Campaign Manager', selected: false },
    { value: 'TemplateDesigner', label: 'Template Designer', selected: false },
    { value: 'ContactManager', label: 'Contact Manager', selected: false },
    { value: 'Analyst', label: 'Analyst', selected: false }
  ]);

  selectedRoles = computed(() => 
    this.roleOptions()
      .filter(r => r.selected)
      .map(r => r.value)
  );

  constructor() {
    const userRoles = this.data.member.roles;
    this.roleOptions.update(options => 
      options.map(opt => ({
        ...opt,
        selected: userRoles.includes(opt.value)
      }))
    );
  }

  toggleRole(role: RoleOption): void {
    this.roleOptions.update(options => 
      options.map(opt => opt.value === role.value 
        ? { ...opt, selected: !opt.selected } 
        : opt
      )
    );
  }

  save(): void {
    const tenantId = this.tenantState.activeTenantId();
    const roles = this.selectedRoles();

    if (!tenantId || roles.length === 0) return;

    this.isSubmitting.set(true);
    this.teamService.updateMemberRoles(tenantId, this.member.userId, roles).subscribe({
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
