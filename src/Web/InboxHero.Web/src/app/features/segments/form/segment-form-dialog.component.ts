import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, FormGroup, FormArray, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatDialogModule, MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import {
  Segment,
  Criteria,
  CriteriaOperation,
  SegmentOperation,
  CreateSegmentRequest,
  UpdateSegmentRequest
} from '../models/segment.model';
import { SegmentsService } from '../segments.service';
import { ContactsService } from '../../contacts/contacts.service';
import { ContactFieldType } from '../../contacts/models/contact.model';
import { NotificationService } from '../../../shared/services/notification.service';

export interface SegmentFormDialogData {
  segment: Segment | null;
}

export interface SegmentFieldOption {
  value: string;
  label: string;
  type: ContactFieldType;
}

@Component({
  selector: 'app-segment-form-dialog',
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
  templateUrl: './segment-form-dialog.component.html',
  styleUrl: './segment-form-dialog.component.scss'
})
export class SegmentFormDialogComponent implements OnInit {
  private fb = inject(FormBuilder);
  private segmentsService = inject(SegmentsService);
  private contactsService = inject(ContactsService);
  private notifications = inject(NotificationService);
  dialogRef = inject(MatDialogRef<SegmentFormDialogComponent>);
  data = inject<SegmentFormDialogData>(MAT_DIALOG_DATA);

  isSubmitting = signal(false);

  private readonly standardFields: SegmentFieldOption[] = [
    { value: 'email', label: 'Email', type: 'String' },
    { value: 'firstName', label: 'First Name', type: 'String' },
    { value: 'lastName', label: 'Last Name', type: 'String' },
    { value: 'phoneNumber', label: 'Phone Number', type: 'String' },
    { value: 'company', label: 'Company', type: 'String' },
    { value: 'jobTitle', label: 'Job Title', type: 'String' },
    { value: 'createdAt', label: 'Created Date', type: 'Date' }
  ];

  fieldOptions = signal<SegmentFieldOption[]>([...this.standardFields]);

  private readonly allOperationOptions: { value: CriteriaOperation; label: string; types: ContactFieldType[] }[] = [
    { value: 'Equals', label: 'is', types: ['String', 'Number', 'Date', 'Boolean'] },
    { value: 'NotEquals', label: 'is not', types: ['String', 'Number', 'Date', 'Boolean'] },
    { value: 'Contains', label: 'contains', types: ['String'] },
    { value: 'GreaterThan', label: 'greater than / after', types: ['Number', 'Date'] },
    { value: 'LessThan', label: 'less than / before', types: ['Number', 'Date'] }
  ];

  form: FormGroup = this.fb.group({
    name: [this.data.segment?.name ?? '', [Validators.required, Validators.maxLength(200)]],
    segmentOperation: [this.data.segment?.criteria?.segmentOperation ?? ('And' as SegmentOperation)],
    criteria: this.fb.array([])
  });

  constructor() {
    this.initCriteria();
  }

  ngOnInit(): void {
    this.contactsService.getSchema().subscribe({
      next: schema => {
        const customOptions: SegmentFieldOption[] = (schema?.fields ?? []).map(f => ({
          value: `customFields.${f.type.toLowerCase()}.${f.name}`,
          label: `${f.displayName} (Custom)`,
          type: f.type
        }));
        this.fieldOptions.set([...this.standardFields, ...customOptions]);
      }
    });
  }

  get isEditMode(): boolean {
    return !!this.data.segment;
  }

  get dialogTitle(): string {
    return this.isEditMode ? 'Edit Segment' : 'Add New Segment';
  }

  get criteriaArray(): FormArray {
    return this.form.get('criteria') as FormArray;
  }

  getFieldType(fieldValue: string): ContactFieldType {
    const found = this.fieldOptions().find(f => f.value === fieldValue);
    if (found) {
      return found.type;
    }
    if (fieldValue?.startsWith('customFields.number.')) return 'Number';
    if (fieldValue?.startsWith('customFields.date.')) return 'Date';
    if (fieldValue?.startsWith('customFields.boolean.')) return 'Boolean';
    return 'String';
  }

  getOperationsForField(fieldValue: string): { value: CriteriaOperation; label: string }[] {
    const type = this.getFieldType(fieldValue);
    return this.allOperationOptions.filter(op => op.types.includes(type));
  }

  onFieldChange(index: number): void {
    const group = this.criteriaArray.at(index) as FormGroup;
    const fieldVal = group.get('field')?.value ?? 'email';
    const allowedOps = this.getOperationsForField(fieldVal);
    const currentOp = group.get('operation')?.value as CriteriaOperation;
    if (!allowedOps.some(op => op.value === currentOp)) {
      group.get('operation')?.setValue(allowedOps[0]?.value ?? 'Equals');
    }
    const fieldType = this.getFieldType(fieldVal);
    if (fieldType === 'Boolean') {
      const currentVal = group.get('value')?.value;
      if (currentVal !== 'true' && currentVal !== 'false') {
        group.get('value')?.setValue('true');
      }
    }
  }

  private initCriteria(): void {
    const segment = this.data.segment;
    if (segment?.criteria?.subCriteria && segment.criteria.subCriteria.length > 0) {
      segment.criteria.subCriteria.forEach(c => this.addCriteria(c));
    } else if (segment?.criteria?.field) {
      this.addCriteria(segment.criteria);
    } else {
      this.addCriteria();
    }
  }

  addCriteria(criteria?: Criteria): void {
    const group = this.fb.group({
      field: [criteria?.field ?? 'email', Validators.required],
      operation: [criteria?.operation ?? 'Equals', Validators.required],
      value: [criteria?.value ?? '', Validators.required]
    });
    this.criteriaArray.push(group);
  }

  removeCriteria(index: number): void {
    if (this.criteriaArray.length > 1) {
      this.criteriaArray.removeAt(index);
    }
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

    const formValue = this.form.value;
    const criteria: Criteria = {
      segmentOperation: formValue.segmentOperation,
      subCriteria: formValue.criteria.map((c: { field: string; operation: CriteriaOperation; value: string }) => ({
        field: c.field,
        operation: c.operation,
        value: String(c.value)
      }))
    };

    if (this.isEditMode && this.data.segment) {
      const request: UpdateSegmentRequest = { name: formValue.name, criteria };

      this.segmentsService.updateSegment(this.data.segment.id, request).subscribe({
        next: segment => {
          this.isSubmitting.set(false);
          this.dialogRef.close(segment);
        },
        error: err => {
          this.isSubmitting.set(false);
          this.notifications.error(err?.error?.detail || err?.error?.title || 'Failed to update segment');
        }
      });
    } else {
      const request: CreateSegmentRequest = { name: formValue.name, criteria };

      this.segmentsService.createSegment(request).subscribe({
        next: segment => {
          this.isSubmitting.set(false);
          this.dialogRef.close(segment);
        },
        error: err => {
          this.isSubmitting.set(false);
          this.notifications.error(err?.error?.detail || err?.error?.title || 'Failed to create segment');
        }
      });
    }
  }
}
