import { Component, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatDialogModule, MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatButtonModule } from '@angular/material/button';
import { MatSelectModule } from '@angular/material/select';
import { CatalogTemplate, CreateCatalogTemplateRequest, UpdateCatalogTemplateRequest } from '../models/template.model';
import { CatalogService } from '../catalog.service';
import { tryBeginFormSubmit } from '../../../shared/utils/form-dialog.util';

export interface CatalogTemplateFormDialogData {
  template: CatalogTemplate | null;
}

@Component({
  selector: 'app-catalog-template-form-dialog',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatButtonModule,
    MatSelectModule
  ],
  templateUrl: './catalog-template-form-dialog.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './catalog-template-form-dialog.component.scss'
})
export class CatalogTemplateFormDialogComponent {
  private readonly fb = inject(FormBuilder);
  private readonly catalogService = inject(CatalogService);
  readonly dialogRef = inject(MatDialogRef<CatalogTemplateFormDialogComponent>);
  readonly data = inject<CatalogTemplateFormDialogData>(MAT_DIALOG_DATA);

  readonly isSubmitting = signal(false);

  readonly categories = ['Onboarding', 'Product', 'Newsletter', 'Promotional', 'Events'];

  readonly form: FormGroup = this.fb.group({
    slug: [
      { value: this.data.template?.slug ?? '', disabled: this.isEditMode },
      this.isEditMode ? [] : [Validators.required, Validators.maxLength(100), Validators.pattern(/^[a-z0-9]+(-[a-z0-9]+)*$/)]
    ],
    name: [this.data.template?.name ?? '', [Validators.required, Validators.maxLength(200)]],
    category: [this.data.template?.category ?? 'Onboarding', [Validators.required, Validators.maxLength(100)]],
    subject: [this.data.template?.subject ?? '', [Validators.maxLength(500)]],
    description: [this.data.template?.description ?? '', [Validators.maxLength(1000)]]
  });

  get isEditMode(): boolean {
    return !!this.data.template;
  }

  get dialogTitle(): string {
    return this.isEditMode ? 'Edit Catalog Template' : 'New Catalog Template';
  }

  onCancel(): void {
    this.dialogRef.close();
  }

  onSubmit(): void {
    if (!tryBeginFormSubmit(this.form, this.isSubmitting)) {
      return;
    }

    if (this.isEditMode && this.data.template) {
      const request: UpdateCatalogTemplateRequest = {
        name: this.form.value.name,
        category: this.form.value.category,
        subject: this.form.value.subject || undefined,
        description: this.form.value.description || undefined
      };

      this.catalogService.updateCatalogTemplate(this.data.template.id, request).subscribe({
        next: updated => {
          this.isSubmitting.set(false);
          this.dialogRef.close(updated);
        },
        error: () => this.isSubmitting.set(false)
      });
    } else {
      const request: CreateCatalogTemplateRequest = {
        slug: this.form.getRawValue().slug,
        name: this.form.value.name,
        category: this.form.value.category,
        subject: this.form.value.subject || undefined,
        description: this.form.value.description || undefined
      };

      this.catalogService.createCatalogTemplate(request).subscribe({
        next: created => {
          this.isSubmitting.set(false);
          this.dialogRef.close(created);
        },
        error: () => this.isSubmitting.set(false)
      });
    }
  }
}
