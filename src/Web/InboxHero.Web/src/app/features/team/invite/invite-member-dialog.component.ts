import { Component, inject, signal, computed, OnInit } from '@angular/core';
import { MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatIconModule } from '@angular/material/icon';
import { MatTooltipModule } from '@angular/material/tooltip';
import { ReactiveFormsModule, FormBuilder, Validators } from '@angular/forms';
import { toSignal } from '@angular/core/rxjs-interop';
import { TeamService } from '../team.service';
import { AuthService } from '../../../core/auth/auth.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { ROLE_OPTIONS, RoleOption } from '../team-roles';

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
  styleUrl: './invite-member-dialog.component.scss'
})
export class InviteMemberDialogComponent implements OnInit {
  private dialogRef = inject(MatDialogRef<InviteMemberDialogComponent>);
  private teamService = inject(TeamService);
  private authService = inject(AuthService);
  private notifications = inject(NotificationService);
  private fb = inject(FormBuilder);

  form = this.fb.group({
    email: ['', [Validators.required, Validators.email]]
  });

  roleOptions = signal(
    ROLE_OPTIONS.map(r => ({ ...r, selected: false }))
  );

  invitationUrl = signal<string | null>(null);
  isSubmitting = signal(false);

  // Convert form valueChanges to a signal so computed can track it
  formValue = toSignal(this.form.valueChanges, { initialValue: this.form.value });

  selectedRoles = computed(() => 
    this.roleOptions().filter(r => r.selected).map(r => r.value)
  );

  canSubmit = computed(() => {
    // Access formValue() to make this computed reactive to form changes
    this.formValue();
    
    const emailControl = this.form.get('email');
    const email = emailControl?.value?.trim() || '';
    const hasValidEmail = email.length > 0 && !emailControl?.hasError('email') && !emailControl?.hasError('required');
    const hasSelectedRoles = this.selectedRoles().length > 0;
    const isNotSubmitting = !this.isSubmitting();
    
    return hasValidEmail && hasSelectedRoles && isNotSubmitting;
  });

  ngOnInit(): void {
    // Ensure form updates trigger reactivity
    this.form.statusChanges.subscribe();
  }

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
      error: () => {
        this.notifications.error('Failed to send invitation');
        this.isSubmitting.set(false);
      }
    });
  }

  copyToClipboard(): void {
    const url = this.invitationUrl();
    if (!url) return;

    navigator.clipboard.writeText(url).then(() => {
      this.notifications.success('Invitation URL copied to clipboard');
    });
  }

  cancel(): void {
    this.dialogRef.close(false);
  }

  close(): void {
    this.dialogRef.close(this.invitationUrl() !== null);
  }
}
