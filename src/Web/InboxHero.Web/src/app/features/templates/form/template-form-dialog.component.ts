import { Component, Inject, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatDialogModule, MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { EmailTemplate, CreateTemplateRequest, UpdateTemplateRequest } from '../models/template.model';
import { TemplatesService } from '../templates.service';

export interface TemplateFormDialogData {
  template: EmailTemplate | null;
}

@Component({
  selector: 'app-template-form-dialog',
  standalone: true,
  imports: [
    CommonModule,
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatButtonModule,
    MatCheckboxModule
  ],
  templateUrl: './template-form-dialog.component.html',
  styleUrl: './template-form-dialog.component.scss'
})
export class TemplateFormDialogComponent {
  private fb = inject(FormBuilder);
  private templatesService = inject(TemplatesService);

  form: FormGroup;
  isSubmitting = false;

  get isEditMode(): boolean {
    return !!this.data.template;
  }

  get dialogTitle(): string {
    return this.isEditMode ? 'Edit Template' : 'Add New Template';
  }

  constructor(
    public dialogRef: MatDialogRef<TemplateFormDialogComponent>,
    @Inject(MAT_DIALOG_DATA) public data: TemplateFormDialogData
  ) {
    this.form = this.fb.group({
      name: [data.template?.name || '', [Validators.required, Validators.maxLength(200)]],
      subject: [data.template?.subject || '', [Validators.maxLength(500)]],
      description: [data.template?.description || '', [Validators.maxLength(1000)]],
      isDraft: [data.template?.isDraft ?? true]
    });
  }

  onCancel(): void {
    this.dialogRef.close();
  }

  onSubmit(): void {
    if (this.form.invalid || this.isSubmitting) {
      this.form.markAllAsTouched();
      return;
    }

    this.isSubmitting = true;

    if (this.isEditMode && this.data.template) {
      const request: UpdateTemplateRequest = {
        name: this.form.value.name,
        subject: this.form.value.subject || undefined,
        description: this.form.value.description || undefined
      };

      this.templatesService.updateTemplate(this.data.template.id, request).subscribe({
        next: (template) => {
          this.isSubmitting = false;
          this.dialogRef.close(template);
        },
        error: () => {
          this.isSubmitting = false;
        }
      });
    } else {
      const request: CreateTemplateRequest = {
        name: this.form.value.name,
        subject: this.form.value.subject || undefined,
        description: this.form.value.description || undefined,
        isDraft: this.form.value.isDraft
      };

      this.templatesService.createTemplate(request).subscribe({
        next: (template) => {
          this.isSubmitting = false;
          this.dialogRef.close(template);
        },
        error: () => {
          this.isSubmitting = false;
        }
      });
    }
  }
}
