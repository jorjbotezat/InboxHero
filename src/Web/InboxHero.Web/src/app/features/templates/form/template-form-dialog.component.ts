import { Component, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatDialogModule, MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatSelectModule } from '@angular/material/select';
import { finalize, of, switchMap } from 'rxjs';
import { EmailTemplate, CreateTemplateRequest, UpdateTemplateRequest } from '../models/template.model';
import { TemplatesService } from '../templates.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { tryBeginFormSubmit } from '../../../shared/utils/form-dialog.util';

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
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './template-form-dialog.component.scss'
})
export class TemplateFormDialogComponent {
  private fb = inject(FormBuilder);
  private templatesService = inject(TemplatesService);
  private notifications = inject(NotificationService);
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
    if (!tryBeginFormSubmit(this.form, this.isSubmitting)) {
      return;
    }

    if (this.isEditMode && this.data.template) {
      const template = this.data.template;
      const initialIsDraft = template.isDraft;
      const newIsDraft = !!this.form.value.isDraft;

      const request: UpdateTemplateRequest = {
        name: this.form.value.name,
        subject: this.form.value.subject || undefined,
        description: this.form.value.description || undefined
      };

      this.templatesService
        .updateTemplate(template.id, request)
        .pipe(
          switchMap(() => {
            if (initialIsDraft === newIsDraft) {
              return of(undefined);
            }
            return newIsDraft
              ? this.templatesService.unpublishTemplate(template.id)
              : this.templatesService.publishTemplate(template.id);
          }),
          finalize(() => this.isSubmitting.set(false))
        )
        .subscribe({
          next: () => this.dialogRef.close(true),
          error: () => {
            this.notifications.error(
              initialIsDraft !== newIsDraft
                ? 'Failed to update template status. Ensure the template has content before publishing.'
                : 'Failed to update template.'
            );
          }
        });
    } else {
      const request: CreateTemplateRequest = {
        name: this.form.value.name,
        subject: this.form.value.subject || undefined,
        description: this.form.value.description || undefined,
        isDraft: this.form.value.isDraft,
        isVisualTemplate: this.isVisualTemplate()
      };

      this.templatesService
        .createTemplate(request)
        .pipe(finalize(() => this.isSubmitting.set(false)))
        .subscribe({
          next: template => this.dialogRef.close(template),
          error: () => this.notifications.error('Failed to create template.')
        });
    }
  }
}
