import { Component, Inject, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormBuilder, FormGroup, FormArray, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatDialogModule, MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { Segment, Criteria, CriteriaOperation, SegmentOperation, CreateSegmentRequest, UpdateSegmentRequest } from '../models/segment.model';
import { SegmentsService } from '../segments.service';

export interface SegmentFormDialogData {
  segment: Segment | null;
}

@Component({
  selector: 'app-segment-form-dialog',
  standalone: true,
  imports: [
    CommonModule,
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
export class SegmentFormDialogComponent {
  private fb = inject(FormBuilder);
  private segmentsService = inject(SegmentsService);

  form: FormGroup;
  isSubmitting = false;

  fieldOptions = [
    { value: 'email', label: 'Email' },
    { value: 'firstName', label: 'First Name' },
    { value: 'lastName', label: 'Last Name' }
  ];

  operationOptions: { value: CriteriaOperation; label: string }[] = [
    { value: 'Equals', label: 'is' },
    { value: 'Contains', label: 'contains' },
    { value: 'StartsWith', label: 'starts with' },
    { value: 'EndsWith', label: 'ends with' }
  ];

  get isEditMode(): boolean {
    return !!this.data.segment;
  }

  get dialogTitle(): string {
    return this.isEditMode ? 'Edit Segment' : 'Add New Segment';
  }

  get criteriaArray(): FormArray {
    return this.form.get('criteria') as FormArray;
  }

  constructor(
    public dialogRef: MatDialogRef<SegmentFormDialogComponent>,
    @Inject(MAT_DIALOG_DATA) public data: SegmentFormDialogData
  ) {
    this.form = this.fb.group({
      name: [data.segment?.name || '', [Validators.required, Validators.maxLength(200)]],
      segmentOperation: [data.segment?.criteria?.segmentOperation || 'And' as SegmentOperation],
      criteria: this.fb.array([])
    });

    this.initCriteria();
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
      field: [criteria?.field || 'email', Validators.required],
      operation: [criteria?.operation || 'Equals', Validators.required],
      value: [criteria?.value || '', Validators.required]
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
    if (this.form.invalid || this.isSubmitting) {
      this.form.markAllAsTouched();
      return;
    }

    this.isSubmitting = true;

    const formValue = this.form.value;
    const criteria: Criteria = {
      segmentOperation: formValue.segmentOperation,
      subCriteria: formValue.criteria.map((c: { field: string; operation: CriteriaOperation; value: string }) => ({
        field: c.field,
        operation: c.operation,
        value: c.value
      }))
    };

    if (this.isEditMode && this.data.segment) {
      const request: UpdateSegmentRequest = {
        name: formValue.name,
        criteria
      };

      this.segmentsService.updateSegment(this.data.segment.id, request).subscribe({
        next: (segment) => {
          this.isSubmitting = false;
          this.dialogRef.close(segment);
        },
        error: () => {
          this.isSubmitting = false;
        }
      });
    } else {
      const request: CreateSegmentRequest = {
        name: formValue.name,
        criteria
      };

      this.segmentsService.createSegment(request).subscribe({
        next: (segment) => {
          this.isSubmitting = false;
          this.dialogRef.close(segment);
        },
        error: () => {
          this.isSubmitting = false;
        }
      });
    }
  }
}
