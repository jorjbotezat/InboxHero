import { Component, inject, signal } from '@angular/core';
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
  dialogRef = inject(MatDialogRef<ContactFormDialogComponent>);
  data = inject<ContactFormDialogData>(MAT_DIALOG_DATA);

  isSubmitting = signal(false);

  form: FormGroup = this.fb.group({
    email: [
      { value: this.data.contact?.email ?? '', disabled: this.isEditMode },
      [Validators.required, Validators.email, Validators.maxLength(255)]
    ],
    firstName: [this.data.contact?.firstName ?? '', [Validators.maxLength(100)]],
    lastName: [this.data.contact?.lastName ?? '', [Validators.maxLength(100)]]
  });

  get isEditMode(): boolean {
    return !!this.data.contact;
  }

  get dialogTitle(): string {
    return this.isEditMode ? 'Edit Contact' : 'Add New Contact';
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

    if (this.isEditMode && this.data.contact) {
      const request: UpdateContactRequest = {
        firstName: this.form.value.firstName || undefined,
        lastName: this.form.value.lastName || undefined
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
        lastName: this.form.value.lastName || undefined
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
