import { Component, OnInit, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormBuilder, FormGroup, FormArray, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatDialogModule, MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import {
  Segment,
  Criteria,
  CriteriaOperation,
  SegmentOperation,
  CreateSegmentRequest,
  UpdateSegmentRequest,
  isEngagementOperation,
  normalizeGuidD
} from '../models/segment.model';
import { SegmentsService } from '../segments.service';
import { ContactsService } from '../../contacts/contacts.service';
import { ContactFieldType } from '../../contacts/models/contact.model';
import { CampaignsService } from '../../campaigns/campaigns.service';
import { Campaign } from '../../campaigns/models/campaign.model';
import { CampaignAnalyticsService, LinkSummary } from '../../campaigns/analytics/analytics.service';
import { NotificationService } from '../../../shared/services/notification.service';

export interface SegmentFormDialogData {
  segment: Segment | null;
  initialName?: string;
  initialCriteria?: Criteria;
}

export type SegmentFieldOptionType = ContactFieldType | 'CampaignEngagement';

export interface SegmentFieldOption {
  value: string;
  label: string;
  type: SegmentFieldOptionType;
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
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './segment-form-dialog.component.scss'
})
export class SegmentFormDialogComponent implements OnInit {
  private fb = inject(FormBuilder);
  private segmentsService = inject(SegmentsService);
  private contactsService = inject(ContactsService);
  private campaignsService = inject(CampaignsService);
  private analyticsService = inject(CampaignAnalyticsService);
  private notifications = inject(NotificationService);
  dialogRef = inject(MatDialogRef<SegmentFormDialogComponent>);
  data = inject<SegmentFormDialogData>(MAT_DIALOG_DATA);

  isSubmitting = signal(false);
  campaigns = signal<Campaign[]>([]);
  campaignLinksMap = signal<Record<string, LinkSummary[]>>({});
  private readonly loadingLinksFor = new Set<string>();

  private readonly standardFields: SegmentFieldOption[] = [
    { value: 'email', label: 'Email', type: 'String' },
    { value: 'firstName', label: 'First Name', type: 'String' },
    { value: 'lastName', label: 'Last Name', type: 'String' },
    { value: 'phoneNumber', label: 'Phone Number', type: 'String' },
    { value: 'company', label: 'Company', type: 'String' },
    { value: 'jobTitle', label: 'Job Title', type: 'String' },
    { value: 'createdAt', label: 'Created Date', type: 'Date' },
    { value: 'campaignEngagement', label: 'Campaign Engagement', type: 'CampaignEngagement' }
  ];

  fieldOptions = signal<SegmentFieldOption[]>([...this.standardFields]);

  private readonly allOperationOptions: {
    value: CriteriaOperation;
    label: string;
    types: SegmentFieldOptionType[];
  }[] = [
    { value: 'Equals', label: 'is', types: ['String', 'Number', 'Date', 'Boolean'] },
    { value: 'NotEquals', label: 'is not', types: ['String', 'Number', 'Date', 'Boolean'] },
    { value: 'Contains', label: 'contains', types: ['String'] },
    { value: 'GreaterThan', label: 'greater than / after', types: ['Number', 'Date'] },
    { value: 'LessThan', label: 'less than / before', types: ['Number', 'Date'] },
    { value: 'HasOpenedCampaign', label: 'opened campaign', types: ['CampaignEngagement'] },
    { value: 'HasNotOpenedCampaign', label: 'did not open campaign', types: ['CampaignEngagement'] },
    { value: 'HasClickedLink', label: 'clicked any link in campaign', types: ['CampaignEngagement'] },
    { value: 'HasNotClickedLink', label: 'did not click any link in campaign', types: ['CampaignEngagement'] },
    { value: 'HasClickedSpecificLink', label: 'clicked specific link in campaign', types: ['CampaignEngagement'] },
    { value: 'HasNotClickedSpecificLink', label: 'did not click specific link in campaign', types: ['CampaignEngagement'] },
    { value: 'HasFailedCampaignDelivery', label: 'failed delivery in campaign', types: ['CampaignEngagement'] }
  ];

  form: FormGroup = this.fb.group({
    name: [
      this.data.segment?.name ?? this.data.initialName ?? '',
      [Validators.required, Validators.maxLength(200)]
    ],
    segmentOperation: [
      this.data.segment?.criteria?.segmentOperation ??
        this.data.initialCriteria?.segmentOperation ??
        ('And' as SegmentOperation)
    ],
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

    this.campaignsService
      .getCampaigns(1, 100)
      .pipe(catchError(() => of(null)))
      .subscribe(result => {
        const eligible = (result?.items ?? []).filter(
          c => c.status === 'Completed' || c.status === 'Running' || c.status === 'Paused'
        );
        this.campaigns.set(eligible);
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

  getFieldType(fieldValue: string): SegmentFieldOptionType {
    const found = this.fieldOptions().find(f => f.value === fieldValue);
    if (found) {
      return found.type;
    }
    if (fieldValue === 'campaignEngagement') return 'CampaignEngagement';
    if (fieldValue?.startsWith('customFields.number.')) return 'Number';
    if (fieldValue?.startsWith('customFields.date.')) return 'Date';
    if (fieldValue?.startsWith('customFields.boolean.')) return 'Boolean';
    return 'String';
  }

  getOperationsForField(fieldValue: string): { value: CriteriaOperation; label: string }[] {
    const type = this.getFieldType(fieldValue);
    return this.allOperationOptions.filter(op => op.types.includes(type));
  }

  isLinkOperation(op?: CriteriaOperation | string | null): boolean {
    return op === 'HasClickedSpecificLink' || op === 'HasNotClickedSpecificLink';
  }

  hasCampaignOption(campaignId: string): boolean {
    return this.campaigns().some(c => c.id === campaignId);
  }

  hasLinkOption(campaignId: string, linkId: string): boolean {
    return this.getLinksForCampaign(campaignId).some(l => l.linkId === linkId);
  }

  getLinksForCampaign(campaignId: string): LinkSummary[] {
    if (!campaignId) return [];
    return this.campaignLinksMap()[campaignId] ?? [];
  }

  loadLinksForCampaign(campaignId: string): void {
    if (!campaignId || this.campaignLinksMap()[campaignId] || this.loadingLinksFor.has(campaignId)) {
      return;
    }

    this.loadingLinksFor.add(campaignId);
    this.analyticsService
      .getLinkSummaries(campaignId)
      .pipe(catchError(() => of([] as LinkSummary[])))
      .subscribe(links => {
        this.loadingLinksFor.delete(campaignId);
        this.campaignLinksMap.update(map => ({ ...map, [campaignId]: links }));
      });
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
    if (fieldType === 'CampaignEngagement') {
      group.patchValue({ campaignId: '', linkId: '', value: '' });
      return;
    }

    group.patchValue({ campaignId: '', linkId: '' });
    if (isEngagementOperation(currentOp)) {
      group.get('value')?.setValue('');
    }
    if (fieldType === 'Boolean') {
      const currentVal = group.get('value')?.value;
      if (currentVal !== 'true' && currentVal !== 'false') {
        group.get('value')?.setValue('true');
      }
    }
  }

  onOperationChange(index: number): void {
    const group = this.criteriaArray.at(index) as FormGroup;
    const fieldVal = group.get('field')?.value ?? 'email';
    if (this.getFieldType(fieldVal) !== 'CampaignEngagement') {
      return;
    }

    const op = group.get('operation')?.value as CriteriaOperation;
    const campaignId = (group.get('campaignId')?.value as string) ?? '';
    if (this.isLinkOperation(op)) {
      if (campaignId) {
        this.loadLinksForCampaign(campaignId);
      }
    } else {
      group.get('linkId')?.setValue('');
    }
    this.syncEngagementValue(group);
  }

  onEngagementTargetChange(index: number, clearLink = false): void {
    const group = this.criteriaArray.at(index) as FormGroup;
    if (clearLink) {
      group.get('linkId')?.setValue('');
    }

    const op = group.get('operation')?.value as CriteriaOperation;
    const campaignId = (group.get('campaignId')?.value as string) ?? '';
    if (campaignId && this.isLinkOperation(op)) {
      this.loadLinksForCampaign(campaignId);
    }
    this.syncEngagementValue(group);
  }

  private syncEngagementValue(group: FormGroup): void {
    const op = group.get('operation')?.value as CriteriaOperation;
    const campaignId = (group.get('campaignId')?.value as string) ?? '';
    const linkId = (group.get('linkId')?.value as string) ?? '';
    const syncedValue = this.isLinkOperation(op)
      ? campaignId && linkId
        ? `${campaignId}:${linkId}`
        : ''
      : campaignId;
    group.get('value')?.setValue(syncedValue);
  }

  private initCriteria(): void {
    const sourceCriteria = this.data.segment?.criteria ?? this.data.initialCriteria;
    if (sourceCriteria?.subCriteria && sourceCriteria.subCriteria.length > 0) {
      sourceCriteria.subCriteria.forEach(c => this.addCriteria(c));
    } else if (sourceCriteria?.field || isEngagementOperation(sourceCriteria?.operation)) {
      this.addCriteria(sourceCriteria);
    } else {
      this.addCriteria();
    }
  }

  addCriteria(criteria?: Criteria): void {
    const isEngagement =
      isEngagementOperation(criteria?.operation) || criteria?.field === 'campaignEngagement';
    const field = isEngagement ? 'campaignEngagement' : (criteria?.field ?? 'email');
    const operation: CriteriaOperation =
      criteria?.operation ?? (isEngagement ? 'HasOpenedCampaign' : 'Equals');

    let campaignId = '';
    let linkId = '';

    if (isEngagement) {
      const rawValue = criteria?.value ?? '';
      if (rawValue.includes(':')) {
        const [parsedCampaignId, parsedLinkId] = rawValue.split(':', 2);
        campaignId = normalizeGuidD(parsedCampaignId);
        linkId = normalizeGuidD(parsedLinkId);
      } else {
        campaignId = normalizeGuidD(rawValue);
      }

      if (campaignId && this.isLinkOperation(operation)) {
        this.loadLinksForCampaign(campaignId);
      }
    }

    const initialValue = isEngagement
      ? this.isLinkOperation(operation)
        ? campaignId && linkId
          ? `${campaignId}:${linkId}`
          : ''
        : campaignId
      : (criteria?.value ?? '');

    const group = this.fb.group({
      field: [field, Validators.required],
      operation: [operation, Validators.required],
      value: [initialValue, Validators.required],
      campaignId: [campaignId],
      linkId: [linkId]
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
      subCriteria: formValue.criteria.map(
        (c: {
          field: string;
          operation: CriteriaOperation;
          value: string;
          campaignId?: string;
          linkId?: string;
        }) => {
          if (c.field === 'campaignEngagement') {
            const campaignId = c.campaignId ?? '';
            const linkId = c.linkId ?? '';
            const value =
              campaignId && linkId && this.isLinkOperation(c.operation)
                ? `${campaignId}:${linkId}`
                : campaignId;
            return {
              field: 'id',
              operation: c.operation,
              value
            };
          }

          return {
            field: c.field,
            operation: c.operation,
            value: String(c.value)
          };
        }
      )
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
