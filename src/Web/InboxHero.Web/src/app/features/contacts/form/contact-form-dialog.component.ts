import { Component, OnInit, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormBuilder, FormControl, FormGroup, ReactiveFormsModule, ValidatorFn, Validators } from '@angular/forms';
import { MatDialogModule, MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import {
  Contact,
  CreateContactRequest,
  CustomFieldDefinition,
  UpdateContactRequest
} from '../models/contact.model';
import { ContactsService } from '../contacts.service';
import { NotificationService } from '../../../shared/services/notification.service';

export interface ContactFormDialogData {
  contact: Contact | null;
}

@Component({
  selector: 'app-contact-form-dialog',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatButtonModule,
    MatIconModule
  ],
  templateUrl: './contact-form-dialog.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './contact-form-dialog.component.scss'
})
export class ContactFormDialogComponent implements OnInit {
  private fb = inject(FormBuilder);
  private contactsService = inject(ContactsService);
  private notifications = inject(NotificationService);
  dialogRef = inject(MatDialogRef<ContactFormDialogComponent>);
  data = inject<ContactFormDialogData>(MAT_DIALOG_DATA);

  isSubmitting = signal(false);
  isLoadingSchema = signal(true);
  schemaFields = signal<CustomFieldDefinition[]>([]);

  form: FormGroup = this.fb.group({
    email: [
      { value: this.data.contact?.email ?? '', disabled: this.isEditMode },
      [Validators.required, Validators.email, Validators.maxLength(255)]
    ],
    firstName: [this.data.contact?.firstName ?? '', [Validators.maxLength(100)]],
    lastName: [this.data.contact?.lastName ?? '', [Validators.maxLength(100)]],
    phoneNumber: [this.data.contact?.phoneNumber ?? '', [Validators.maxLength(50)]],
    company: [this.data.contact?.company ?? '', [Validators.maxLength(150)]],
    jobTitle: [this.data.contact?.jobTitle ?? '', [Validators.maxLength(150)]],
    customFields: this.fb.group({})
  });

  get isEditMode(): boolean {
    return !!this.data.contact;
  }

  get dialogTitle(): string {
    return this.isEditMode ? 'Edit Contact' : 'Add New Contact';
  }

  get customFieldsGroup(): FormGroup {
    return this.form.get('customFields') as FormGroup;
  }

  ngOnInit(): void {
    this.contactsService.getSchema().subscribe({
      next: schema => {
        const fields = schema?.fields ?? [];
        this.schemaFields.set(fields);
        const existingCustom = this.data.contact?.customFields ?? {};

        fields.forEach(field => {
          const validators: ValidatorFn[] = [];
          if (field.isRequired) {
            validators.push(Validators.required);
          }
          if (field.type === 'String' && field.validationRegex) {
            try {
              validators.push(Validators.pattern(new RegExp(field.validationRegex)));
            } catch {
              // Ignore malformed client regex; server validates
            }
          }

          let initialValue = existingCustom[field.name] ?? '';
          if (field.type === 'Date' && initialValue.length >= 10) {
            initialValue = initialValue.substring(0, 10);
          }

          this.customFieldsGroup.addControl(
            field.name,
            new FormControl(initialValue, validators)
          );
        });
        this.isLoadingSchema.set(false);
      },
      error: () => {
        this.isLoadingSchema.set(false);
        this.notifications.error('Failed to load custom fields schema');
      }
    });
  }

  onCancel(): void {
    this.dialogRef.close();
  }

  onSubmit(): void {
    if (this.form.invalid || this.isSubmitting() || this.isLoadingSchema()) {
      this.form.markAllAsTouched();
      return;
    }

    this.isSubmitting.set(true);

    const rawCustom = (this.customFieldsGroup.value ?? {}) as Record<string, unknown>;
    const customFields: Record<string, string> = {};
    Object.entries(rawCustom).forEach(([key, val]) => {
      if (val !== null && val !== undefined && String(val).trim() !== '') {
        customFields[key] = String(val).trim();
      }
    });

    const hasCustomFields = Object.keys(customFields).length > 0;

    if (this.isEditMode && this.data.contact) {
      const request: UpdateContactRequest = {
        firstName: this.form.value.firstName || undefined,
        lastName: this.form.value.lastName || undefined,
        phoneNumber: this.form.value.phoneNumber || undefined,
        company: this.form.value.company || undefined,
        jobTitle: this.form.value.jobTitle || undefined,
        customFields: hasCustomFields ? customFields : undefined
      };

      this.contactsService.updateContact(this.data.contact.id, request).subscribe({
        next: contact => {
          this.isSubmitting.set(false);
          this.dialogRef.close(contact);
        },
        error: err => {
          this.isSubmitting.set(false);
          this.notifications.error(err?.error?.detail || err?.error?.title || 'Failed to update contact');
        }
      });
    } else {
      const request: CreateContactRequest = {
        email: this.form.get('email')?.value,
        firstName: this.form.value.firstName || undefined,
        lastName: this.form.value.lastName || undefined,
        phoneNumber: this.form.value.phoneNumber || undefined,
        company: this.form.value.company || undefined,
        jobTitle: this.form.value.jobTitle || undefined,
        customFields: hasCustomFields ? customFields : undefined
      };

      this.contactsService.createContact(request).subscribe({
        next: contact => {
          this.isSubmitting.set(false);
          this.dialogRef.close(contact);
        },
        error: err => {
          this.isSubmitting.set(false);
          this.notifications.error(err?.error?.detail || err?.error?.title || 'Failed to create contact');
        }
      });
    }
  }
}
