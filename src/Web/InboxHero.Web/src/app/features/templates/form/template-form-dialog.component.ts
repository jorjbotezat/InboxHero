import { Component, inject, signal } from '@angular/core';
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatDialogModule, MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatSelectModule } from '@angular/material/select';
import { EmailTemplate, CreateTemplateRequest, UpdateTemplateRequest } from '../models/template.model';
import { TemplatesService } from '../templates.service';

export interface TemplateFormDialogData {
  template: EmailTemplate | null;
}

@Component({
  selector: 'app-template-form-dialog',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatButtonModule,
    MatCheckboxModule,
    MatSelectModule
  ],
  templateUrl: './template-form-dialog.component.html',
  styleUrl: './template-form-dialog.component.scss'
})
export class TemplateFormDialogComponent {
  private fb = inject(FormBuilder);
  private templatesService = inject(TemplatesService);
  dialogRef = inject(MatDialogRef<TemplateFormDialogComponent>);
  data = inject<TemplateFormDialogData>(MAT_DIALOG_DATA);

  isSubmitting = signal(false);
  isVisualTemplate = signal(true);

  form: FormGroup = this.fb.group({
    name: [this.data.template?.name ?? '', [Validators.required, Validators.maxLength(200)]],
    subject: [this.data.template?.subject ?? '', [Validators.maxLength(500)]],
    description: [this.data.template?.description ?? '', [Validators.maxLength(1000)]],
    isDraft: [this.data.template?.isDraft ?? true]
  });

  get isEditMode(): boolean {
    return !!this.data.template;
  }

  get dialogTitle(): string {
    return this.isEditMode ? 'Edit Template' : 'Add New Template';
  }

  onCancel(): void {
    this.dialogRef.close();
  }

  onSubmit(): void {
    if (this.form.invalid || this.isSubmitting()) {
      this.form.markAllAsTouched();
      return;
    }

    this.isSubmitting.set(true);

    if (this.isEditMode && this.data.template) {
      const request: UpdateTemplateRequest = {
        name: this.form.value.name,
        subject: this.form.value.subject || undefined,
        description: this.form.value.description || undefined
      };

      this.templatesService.updateTemplate(this.data.template.id, request).subscribe({
        next: () => {
          this.isSubmitting.set(false);
          this.dialogRef.close(true);
        },
        error: () => this.isSubmitting.set(false)
      });
    } else {
      const request: CreateTemplateRequest = {
        name: this.form.value.name,
        subject: this.form.value.subject || undefined,
        description: this.form.value.description || undefined,
        isDraft: this.form.value.isDraft,
        isVisualTemplate: this.isVisualTemplate()
      };

      this.templatesService.createTemplate(request).subscribe({
        next: template => {
          this.isSubmitting.set(false);
          this.dialogRef.close(template);
        },
        error: () => this.isSubmitting.set(false)
      });
    }
  }
}
