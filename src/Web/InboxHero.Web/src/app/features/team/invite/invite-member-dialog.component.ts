import { Component, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatIconModule } from '@angular/material/icon';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { TeamService } from '../team.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { TenantStateService } from '../../../core/auth/tenant-state.service';

interface RoleOption {
  value: string;
  label: string;
  selected: boolean;
}

@Component({
  selector: 'app-invite-member-dialog',
  standalone: true,
  imports: [
    CommonModule,
    ReactiveFormsModule,
    MatDialogModule,
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatCheckboxModule,
    MatIconModule,
    MatTooltipModule,
    MatProgressSpinnerModule
  ],
  templateUrl: './invite-member-dialog.component.html',
  styleUrl: './invite-member-dialog.component.scss'
})
export class InviteMemberDialogComponent {
  private readonly fb = inject(FormBuilder);
  private readonly teamService = inject(TeamService);
  private readonly dialogRef = inject(MatDialogRef<InviteMemberDialogComponent>);
  private readonly notifications = inject(NotificationService);
  private readonly tenantState = inject(TenantStateService);

  isSubmitting = signal(false);
  invitationUrl = signal<string | null>(null);

  form = this.fb.group({
    email: ['', [Validators.required, Validators.email]]
  });

  roleOptions = signal<RoleOption[]>([
    { value: 'TenantOwner', label: 'Tenant Owner', selected: false },
    { value: 'CampaignManager', label: 'Campaign Manager', selected: true },
    { value: 'TemplateDesigner', label: 'Template Designer', selected: false },
    { value: 'ContactManager', label: 'Contact Manager', selected: false },
    { value: 'Analyst', label: 'Analyst', selected: false }
  ]);

  toggleRole(role: RoleOption): void {
    this.roleOptions.update(options => 
      options.map(opt => opt.value === role.value 
        ? { ...opt, selected: !opt.selected } 
        : opt
      )
    );
  }

  canSubmit(): boolean {
    return this.form.valid && this.roleOptions().some(r => r.selected) && !this.isSubmitting();
  }

  submit(): void {
    if (!this.canSubmit()) return;

    const tenantId = this.tenantState.activeTenantId();
    if (!tenantId) return;

    const email = this.form.value.email!;
    const roles = this.roleOptions().filter(r => r.selected).map(r => r.value);
    
    this.isSubmitting.set(true);

    this.teamService.inviteMember(tenantId, email, roles).subscribe({
      next: (url: string) => {
        this.invitationUrl.set(url);
        this.notifications.success(`Invitation sent to ${email}`);
        this.isSubmitting.set(false);
      },
      error: () => {
        this.isSubmitting.set(false);
      }
    });
  }

  copyToClipboard(): void {
    const url = this.invitationUrl();
    if (url) {
      navigator.clipboard.writeText(url);
      this.notifications.success('Invitation link copied to clipboard');
    }
  }

  close(): void {
    this.dialogRef.close(this.invitationUrl() !== null);
  }

  cancel(): void {
    this.dialogRef.close(false);
  }
}
