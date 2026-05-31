import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatCardModule } from '@angular/material/card';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { ContactSchema, FieldDefinition, FieldDefinitionRequest, FieldType } from '../../contacts/models/contact.model';
import { ContactsService } from '../../contacts/contacts.service';
import { NotificationService } from '../../../shared/services/notification.service';

@Component({
  selector: 'app-contact-schema',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    MatCardModule,
    MatButtonModule,
    MatIconModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatCheckboxModule,
    MatProgressSpinnerModule,
    MatTooltipModule
  ],
  templateUrl: './contact-schema.component.html',
  styleUrl: './contact-schema.component.scss'
})
export class ContactSchemaComponent implements OnInit {
  private contactsService = inject(ContactsService);
  private notifications = inject(NotificationService);
  private fb = inject(FormBuilder);

  schema = signal<ContactSchema | null>(null);
  isLoading = signal(true);
  isSaving = signal(false);
  fieldDefinitions = signal<FieldDefinition[]>([]);

  readonly fieldTypeOptions: { value: FieldType; label: string }[] = [
    { value: 'Text', label: 'Text' },
    { value: 'Integer', label: 'Integer' },
    { value: 'Double', label: 'Double' },
    { value: 'Date', label: 'Date' },
    { value: 'Boolean', label: 'Boolean' },
    { value: 'Url', label: 'URL' }
  ];

  addFieldForm: FormGroup = this.fb.group({
    name: ['', [Validators.required, Validators.maxLength(100), Validators.pattern(/^[a-zA-Z][a-zA-Z0-9_]*$/)]],
    type: ['Text' as FieldType, Validators.required],
    isRequired: [false]
  });

  ngOnInit(): void {
    this.contactsService.getSchema().subscribe(schema => {
      this.schema.set(schema);
      this.fieldDefinitions.set(schema?.fieldDefinitions ? [...schema.fieldDefinitions] : []);
      this.isLoading.set(false);
    });
  }

  addField(): void {
    if (this.addFieldForm.invalid) {
      this.addFieldForm.markAllAsTouched();
      return;
    }

    const value = this.addFieldForm.value as { name: string; type: FieldType; isRequired: boolean };
    const duplicate = this.fieldDefinitions().some(f => f.name.toLowerCase() === value.name.toLowerCase());
    if (duplicate) {
      this.notifications.error(`A field named "${value.name}" already exists.`);
      return;
    }

    this.fieldDefinitions.update(fields => [
      ...fields,
      { name: value.name, type: value.type, isRequired: value.isRequired }
    ]);

    this.addFieldForm.reset({ name: '', type: 'Text', isRequired: false });
  }

  removeField(index: number): void {
    this.fieldDefinitions.update(fields => fields.filter((_, i) => i !== index));
  }

  save(): void {
    if (this.isSaving()) return;

    this.isSaving.set(true);

    const request: { fieldDefinitions: FieldDefinitionRequest[] } = {
      fieldDefinitions: this.fieldDefinitions().map(f => ({
        name: f.name,
        type: f.type,
        isRequired: f.isRequired,
        validationRegex: f.validationRegex,
        errorMessage: f.errorMessage
      }))
    };

    const existing = this.schema();
    const operation = existing
      ? this.contactsService.updateSchema(request)
      : this.contactsService.createSchema(request);

    operation.subscribe({
      next: saved => {
        this.schema.set(saved);
        this.fieldDefinitions.set([...saved.fieldDefinitions]);
        this.isSaving.set(false);
        this.notifications.success('Contact properties saved successfully.');
      },
      error: () => this.isSaving.set(false)
    });
  }
}
