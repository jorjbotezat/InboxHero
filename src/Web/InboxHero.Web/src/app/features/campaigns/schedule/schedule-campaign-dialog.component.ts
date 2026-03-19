import { Component, inject } from '@angular/core';
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatDialogModule, MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatButtonModule } from '@angular/material/button';

export interface ScheduleCampaignDialogData {
  campaignName: string;
}

@Component({
  selector: 'app-schedule-campaign-dialog',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatButtonModule
  ],
  templateUrl: './schedule-campaign-dialog.component.html'
})
export class ScheduleCampaignDialogComponent {
  private fb = inject(FormBuilder);
  dialogRef = inject(MatDialogRef<ScheduleCampaignDialogComponent>);
  data = inject<ScheduleCampaignDialogData>(MAT_DIALOG_DATA);

  minDateTime = new Date().toISOString().slice(0, 16);

  form: FormGroup = this.fb.group({
    scheduledAt: ['', Validators.required]
  });

  onCancel(): void {
    this.dialogRef.close();
  }

  onSubmit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.dialogRef.close(this.form.value.scheduledAt as string);
  }
}
