import { Component, OnInit, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { AbstractControl, FormArray, FormBuilder, FormGroup, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { ContactFieldType, CustomFieldDefinition } from '../models/contact.model';
import { ContactsService } from '../contacts.service';
import { NotificationService } from '../../../shared/services/notification.service';

const RESERVED_FIELD_NAMES = new Set([
  'id',
  'tenantid',
  'tenant_id',
  'email',
  'firstname',
  'first_name',
  'lastname',
  'last_name',
  'phonenumber',
  'phone_number',
  'company',
  'jobtitle',
  'job_title',
  'createdat',
  'created_at',
  'lastmodifiedat',
  'last_modified_at',
  'customfields',
  'custom_fields'
]);

function reservedFieldNameValidator(control: AbstractControl): ValidationErrors | null {
  const val = String(control.value ?? '').trim().toLowerCase();
  return val && RESERVED_FIELD_NAMES.has(val) ? { reservedName: true } : null;
}

@Component({
  selector: 'app-contact-schema-dialog',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatCheckboxModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule
  ],
  templateUrl: './contact-schema-dialog.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './contact-schema-dialog.component.scss'
})
export class ContactSchemaDialogComponent implements OnInit {
  private fb = inject(FormBuilder);
  private contactsService = inject(ContactsService);
  private notifications = inject(NotificationService);
  dialogRef = inject(MatDialogRef<ContactSchemaDialogComponent>);

  isLoading = signal(true);
  isSubmitting = signal(false);

  fieldTypes: { value: ContactFieldType; label: string }[] = [
    { value: 'String', label: 'Text (String)' },
    { value: 'Number', label: 'Number' },
    { value: 'Date', label: 'Date' },
    { value: 'Boolean', label: 'True / False (Boolean)' }
  ];

  form: FormGroup = this.fb.group({
    fields: this.fb.array([])
  });

  get fieldsArray(): FormArray {
    return this.form.get('fields') as FormArray;
  }

  ngOnInit(): void {
    this.contactsService.getSchema().subscribe({
      next: schema => {
        if (schema.fields && schema.fields.length > 0) {
          schema.fields.forEach(f => this.addField(f));
        }
        this.isLoading.set(false);
      },
      error: () => {
        this.isLoading.set(false);
        this.notifications.error('Failed to load custom fields schema');
      }
    });
  }

  addField(field?: CustomFieldDefinition): void {
    const group = this.fb.group({
      displayName: [field?.displayName ?? '', [Validators.required, Validators.maxLength(100)]],
      name: [
        field?.name ?? '',
        [Validators.required, Validators.pattern(/^[a-z][a-z0-9_]{0,63}$/), reservedFieldNameValidator]
      ],
      type: [field?.type ?? ('String' as ContactFieldType), Validators.required],
      isRequired: [field?.isRequired ?? false],
      validationRegex: [field?.validationRegex ?? ''],
      errorMessage: [field?.errorMessage ?? '', [Validators.maxLength(250)]]
    });

    if (field?.name) {
      group.get('name')?.markAsDirty();
    }

    this.fieldsArray.push(group);
  }

  onDisplayNameInput(index: number): void {
    const group = this.fieldsArray.at(index) as FormGroup;
    const nameControl = group.get('name');
    const displayName = group.get('displayName')?.value ?? '';
    if (nameControl && !nameControl.dirty) {
      let slug = displayName
        .toLowerCase()
        .trim()
        .replace(/[^a-z0-9]+/g, '_');
      while (slug.startsWith('_')) {
        slug = slug.slice(1);
      }
      while (slug.endsWith('_')) {
        slug = slug.slice(0, -1);
      }
      slug = slug.replace(/^[0-9]+/, '');
      if (slug) {
        nameControl.setValue(slug.substring(0, 64));
      }
    }
  }

  removeField(index: number): void {
    this.fieldsArray.removeAt(index);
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
    const fields: CustomFieldDefinition[] = this.fieldsArray.value.map((f: CustomFieldDefinition) => ({
      name: f.name.trim().toLowerCase(),
      displayName: f.displayName.trim(),
      type: f.type,
      isRequired: !!f.isRequired,
      validationRegex: f.type === 'String' && f.validationRegex?.trim() ? f.validationRegex.trim() : undefined,
      errorMessage: f.type === 'String' && f.errorMessage?.trim() ? f.errorMessage.trim() : undefined
    }));

    this.contactsService.updateSchema({ fields }).subscribe({
      next: updatedSchema => {
        this.isSubmitting.set(false);
        this.dialogRef.close(updatedSchema);
      },
      error: err => {
        this.isSubmitting.set(false);
        const detail = err?.error?.detail || err?.error?.title || 'Failed to save custom fields schema';
        this.notifications.error(detail);
      }
    });
  }
}
