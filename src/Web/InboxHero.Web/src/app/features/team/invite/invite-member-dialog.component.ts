import { Component, inject, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatIconModule } from '@angular/material/icon';
import { MatTooltipModule } from '@angular/material/tooltip';
import { ReactiveFormsModule, FormBuilder, Validators } from '@angular/forms';
import { TeamService } from '../team.service';
import { AuthService } from '../../../core/auth/auth.service';
import { NotificationService } from '../../../shared/services/notification.service';

interface RoleOption {
  value: string;
  label: string;
  selected: boolean;
}

@Component({
  selector: 'app-invite-member-dialog',
  standalone: true,
  imports: [
    MatDialogModule,
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    MatCheckboxModule,
    MatIconModule,
    MatTooltipModule,
    ReactiveFormsModule
  ],
  templateUrl: './invite-member-dialog.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './invite-member-dialog.component.scss'
})
export class InviteMemberDialogComponent {
  private dialogRef = inject(MatDialogRef<InviteMemberDialogComponent>);
  private teamService = inject(TeamService);
  private authService = inject(AuthService);
  private notifications = inject(NotificationService);
  private fb = inject(FormBuilder);

  form = this.fb.group({
    email: ['', [Validators.required, Validators.email]]
  });

  private formValue = toSignal(this.form.valueChanges);
  private formStatus = toSignal(this.form.statusChanges);

  roleOptions = signal<RoleOption[]>([
    { value: 'CampaignManager', label: 'Campaign Manager', selected: false },
    { value: 'TemplateDesigner', label: 'Template Designer', selected: false },
    { value: 'ContactManager', label: 'Contact Manager', selected: false },
    { value: 'Analyst', label: 'Analyst', selected: false },
    { value: 'TenantOwner', label: 'Tenant Owner', selected: false }
  ]);

  invitationUrl = signal<string | null>(null);
  isSubmitting = signal(false);

  selectedRoles = computed(() => 
    this.roleOptions().filter(r => r.selected).map(r => r.value)
  );

  canSubmit = computed(() => {
    this.formValue();
    this.formStatus();
    const roles = this.selectedRoles();
    const submitting = this.isSubmitting();
    return this.form.valid && roles.length > 0 && !submitting;
  });

  toggleRole(role: RoleOption): void {
    this.roleOptions.update(roles =>
      roles.map(r => r.value === role.value ? { ...r, selected: !r.selected } : r)
    );
  }

  submit(): void {
    if (!this.canSubmit()) return;

    const tenantId = this.authService.currentTenantId();
    if (!tenantId) return;

    const email = this.form.value.email!;
    const roles = this.selectedRoles();

    this.isSubmitting.set(true);
    this.teamService.inviteMember(tenantId, email, roles).subscribe({
      next: (url: string) => {
        this.invitationUrl.set(url);
        this.notifications.success('Invitation sent successfully');
        this.isSubmitting.set(false);
      },
      error: (err) => {
        const detail = err?.error?.detail || err?.error?.title || 'Failed to send invitation';
        this.notifications.error(detail);
        this.isSubmitting.set(false);
      }
    });
  }

  copyToClipboard(): void {
    const url = this.invitationUrl();
    if (!url) return;

    navigator.clipboard
      .writeText(url)
      .then(() => {
        this.notifications.success('Invitation URL copied to clipboard');
      })
      .catch(() => {
        this.notifications.error('Failed to copy invitation URL');
      });
  }

  cancel(): void {
    this.dialogRef.close(false);
  }

  close(): void {
    this.dialogRef.close(this.invitationUrl() !== null);
  }
}
