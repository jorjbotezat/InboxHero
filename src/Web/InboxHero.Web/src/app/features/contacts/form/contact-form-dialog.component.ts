import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatDialogModule, MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { Contact, ContactSchema, CreateContactRequest, UpdateContactRequest } from '../models/contact.model';
import { ContactsService } from '../contacts.service';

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
    MatButtonModule,
    MatIconModule
  ],
  templateUrl: './contact-form-dialog.component.html',
  styleUrl: './contact-form-dialog.component.scss'
})
export class ContactFormDialogComponent implements OnInit {
  private fb = inject(FormBuilder);
  private contactsService = inject(ContactsService);
  dialogRef = inject(MatDialogRef<ContactFormDialogComponent>);
  data = inject<ContactFormDialogData>(MAT_DIALOG_DATA);

  isSubmitting = signal(false);
  schema = signal<ContactSchema | null>(null);

  customFieldsGroup: FormGroup = this.fb.group({});

  form: FormGroup = this.fb.group({
    email: [
      { value: this.data.contact?.email ?? '', disabled: this.isEditMode },
      [Validators.required, Validators.email, Validators.maxLength(255)]
    ],
    firstName: [this.data.contact?.firstName ?? '', [Validators.maxLength(100)]],
    lastName: [this.data.contact?.lastName ?? '', [Validators.maxLength(100)]],
    phoneNumber: [this.data.contact?.phoneNumber ?? '', [Validators.maxLength(50)]],
    company: [this.data.contact?.company ?? '', [Validators.maxLength(200)]],
    jobTitle: [this.data.contact?.jobTitle ?? '', [Validators.maxLength(200)]],
    customFields: this.customFieldsGroup
  });

  get isEditMode(): boolean {
    return !!this.data.contact;
  }

  get dialogTitle(): string {
    return this.isEditMode ? 'Edit Contact' : 'Add New Contact';
  }

  ngOnInit(): void {
    this.contactsService.getSchema().subscribe(schema => {
      this.schema.set(schema);
      if (schema) {
        schema.fieldDefinitions.forEach(field => {
          const existingValue = this.data.contact?.customFields?.[field.name] ?? '';
          const validators = field.isRequired ? [Validators.required] : [];
          this.customFieldsGroup.addControl(field.name, this.fb.control(existingValue, validators));
        });
      }
    });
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

    const customFieldsRaw = this.customFieldsGroup.value as Record<string, string>;
    const customFields = Object.keys(customFieldsRaw).length > 0 ? customFieldsRaw : undefined;

    if (this.isEditMode && this.data.contact) {
      const request: UpdateContactRequest = {
        firstName: this.form.value.firstName || undefined,
        lastName: this.form.value.lastName || undefined,
        phoneNumber: this.form.value.phoneNumber || undefined,
        company: this.form.value.company || undefined,
        jobTitle: this.form.value.jobTitle || undefined,
        customFields
      };

      this.contactsService.updateContact(this.data.contact.id, request).subscribe({
        next: contact => {
          this.isSubmitting.set(false);
          this.dialogRef.close(contact);
        },
        error: () => this.isSubmitting.set(false)
      });
    } else {
      const request: CreateContactRequest = {
        email: this.form.get('email')?.value,
        firstName: this.form.value.firstName || undefined,
        lastName: this.form.value.lastName || undefined,
        phoneNumber: this.form.value.phoneNumber || undefined,
        company: this.form.value.company || undefined,
        jobTitle: this.form.value.jobTitle || undefined,
        customFields
      };

      this.contactsService.createContact(request).subscribe({
        next: contact => {
          this.isSubmitting.set(false);
          this.dialogRef.close(contact);
        },
        error: () => this.isSubmitting.set(false)
      });
    }
  }
}
