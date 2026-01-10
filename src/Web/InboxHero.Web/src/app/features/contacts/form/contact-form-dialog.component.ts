import { Component, Inject, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatDialogModule, MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { Contact, CreateContactRequest, UpdateContactRequest } from '../models/contact.model';
import { ContactsService } from '../contacts.service';

export interface ContactFormDialogData {
  contact: Contact | null;
}

@Component({
  selector: 'app-contact-form-dialog',
  standalone: true,
  imports: [
    CommonModule,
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
export class ContactFormDialogComponent {
  private fb = inject(FormBuilder);
  private contactsService = inject(ContactsService);

  form: FormGroup;
  isSubmitting = false;

  get isEditMode(): boolean {
    return !!this.data.contact;
  }

  get dialogTitle(): string {
    return this.isEditMode ? 'Edit Contact' : 'Add New Contact';
  }

  constructor(
    public dialogRef: MatDialogRef<ContactFormDialogComponent>,
    @Inject(MAT_DIALOG_DATA) public data: ContactFormDialogData
  ) {
    this.form = this.fb.group({
      email: [
        { value: data.contact?.email || '', disabled: this.isEditMode },
        [Validators.required, Validators.email, Validators.maxLength(255)]
      ],
      firstName: [data.contact?.firstName || '', [Validators.maxLength(100)]],
      lastName: [data.contact?.lastName || '', [Validators.maxLength(100)]]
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

    if (this.isEditMode && this.data.contact) {
      const request: UpdateContactRequest = {
        firstName: this.form.value.firstName || undefined,
        lastName: this.form.value.lastName || undefined
      };

      this.contactsService.updateContact(this.data.contact.id, request).subscribe({
        next: (contact) => {
          this.isSubmitting = false;
          this.dialogRef.close(contact);
        },
        error: () => {
          this.isSubmitting = false;
        }
      });
    } else {
      const request: CreateContactRequest = {
        email: this.form.get('email')?.value,
        firstName: this.form.value.firstName || undefined,
        lastName: this.form.value.lastName || undefined
      };

      this.contactsService.createContact(request).subscribe({
        next: (contact) => {
          this.isSubmitting = false;
          this.dialogRef.close(contact);
        },
        error: () => {
          this.isSubmitting = false;
        }
      });
    }
  }
}
