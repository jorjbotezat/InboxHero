import { NgTemplateOutlet } from '@angular/common';
import { Component, DestroyRef, OnInit, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AbstractControl, FormArray, FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatDialogModule, MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { EMPTY, Subject, of } from 'rxjs';
import { catchError, debounceTime, switchMap } from 'rxjs/operators';
import {
  Segment,
  Criteria,
  CriteriaOperation,
  SegmentOperation,
  CreateSegmentRequest,
  UpdateSegmentRequest,
  GenerateSegmentCriteriaResponse,
  ResolvedCampaignMetadataItem,
  ResolvedCustomFieldItem,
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

interface SegmentSnapshot {
  name: string;
  criteria: Criteria;
}

@Component({
  selector: 'app-segment-form-dialog',
  standalone: true,
  imports: [
    NgTemplateOutlet,
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatTooltipModule
  ],
  templateUrl: './segment-form-dialog.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './segment-form-dialog.component.scss'
})
export class SegmentFormDialogComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly segmentsService = inject(SegmentsService);
  private readonly contactsService = inject(ContactsService);
  private readonly campaignsService = inject(CampaignsService);
  private readonly analyticsService = inject(CampaignAnalyticsService);
  private readonly notifications = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  readonly dialogRef = inject(MatDialogRef<SegmentFormDialogComponent>);
  readonly data = inject<SegmentFormDialogData>(MAT_DIALOG_DATA);

  readonly isSubmitting = signal(false);
  readonly campaigns = signal<Campaign[]>([]);
  readonly campaignLinksMap = signal<Record<string, LinkSummary[]>>({});
  readonly campaignNameFallbacks = signal<Record<string, string>>({});
  readonly linkUrlFallbacks = signal<Record<string, string>>({});

  readonly aiPrompt = signal('');
  readonly isGeneratingAi = signal(false);
  readonly aiExplanation = signal<string | null>(null);
  readonly aiWarnings = signal<string[]>([]);
  readonly aiError = signal<string | null>(null);
  readonly confirmedSourcePrompt = signal<string | null>(null);
  readonly undoSnapshot = signal<SegmentSnapshot | null>(null);

  readonly previewCount = signal<number | null>(this.data.segment?.contactCount ?? null);
  readonly isPreviewLoading = signal(false);

  readonly examplePrompts: readonly string[] = [
    'Customers in Germany who opened Autumn Launch',
    'Contacts who clicked the pricing link',
    'Contacts at Acme or Globex created after 2026-01-01'
  ];

  private readonly loadingLinksFor = new Set<string>();
  private readonly previewTrigger$ = new Subject<void>();
  private lastAiSuggestedName: string | null = null;
  private suppressPreviewTrigger = false;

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

  readonly fieldOptions = signal<SegmentFieldOption[]>([...this.standardFields]);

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

  readonly form: FormGroup = this.fb.group({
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
    this.loadSchemaFields();
    this.loadEligibleCampaigns();
    this.setupPreviewSubscription();
    this.setupCriteriaChangePreview();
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

  isGroupControl(control: AbstractControl | null): boolean {
    return Boolean(control?.get('isGroup')?.value);
  }

  asFormGroup(control: AbstractControl): FormGroup {
    return control as FormGroup;
  }

  getGroupSubCriteria(groupIndex: number): FormArray {
    return this.getSubCriteriaArray(this.criteriaArray.at(groupIndex));
  }

  applyExamplePrompt(example: string): void {
    this.aiPrompt.set(example);
  }

  onAiPromptInput(event: Event): void {
    const target = event.target as HTMLTextAreaElement | HTMLInputElement | null;
    this.aiPrompt.set(target?.value ?? '');
  }

  generateWithAi(): void {
    const prompt = this.aiPrompt().trim();
    if (prompt.length < 3 || this.isGeneratingAi()) {
      return;
    }

    const previousSnapshot = this.captureFormSnapshot();
    this.isGeneratingAi.set(true);
    this.aiError.set(null);
    this.aiWarnings.set([]);
    this.aiExplanation.set(null);

    this.segmentsService
      .generateCriteria(prompt)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: response => this.applyAiResponse(response, prompt, previousSnapshot),
        error: err => {
          this.isGeneratingAi.set(false);
          this.aiError.set(
            this.extractErrorMessage(
              err,
              'AI segment builder is currently unavailable. You can still build conditions manually below.'
            )
          );
        }
      });
  }

  undoAiChanges(): void {
    const snapshot = this.undoSnapshot();
    if (!snapshot) {
      return;
    }

    this.form.get('name')?.setValue(snapshot.name);
    this.replaceCriteriaTree(snapshot.criteria);
    this.undoSnapshot.set(null);
    this.aiExplanation.set(null);
    this.aiWarnings.set([]);
    this.aiError.set(null);
    this.confirmedSourcePrompt.set(null);
    this.lastAiSuggestedName = null;
    this.previewTrigger$.next();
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
    const target = normalizeGuidD(campaignId).toLowerCase();
    return this.campaigns().some(c => normalizeGuidD(c.id).toLowerCase() === target);
  }

  hasLinkOption(campaignId: string, linkId: string): boolean {
    const target = normalizeGuidD(linkId).toLowerCase();
    return this.getLinksForCampaign(campaignId).some(l => normalizeGuidD(l.linkId).toLowerCase() === target);
  }

  getCampaignFallbackLabel(campaignId: string): string {
    return this.campaignNameFallbacks()[normalizeGuidD(campaignId).toLowerCase()] ?? 'Selected Campaign';
  }

  getLinkFallbackLabel(campaignId: string, linkId: string): string {
    const key = `${normalizeGuidD(campaignId).toLowerCase()}:${normalizeGuidD(linkId).toLowerCase()}`;
    return this.linkUrlFallbacks()[key] ?? 'Selected Link';
  }

  getLinksForCampaign(campaignId: string): LinkSummary[] {
    if (!campaignId) return [];
    return this.campaignLinksMap()[campaignId] ?? this.campaignLinksMap()[normalizeGuidD(campaignId)] ?? [];
  }

  loadLinksForCampaign(campaignId: string): void {
    if (!campaignId || this.getLinksForCampaign(campaignId).length > 0 || this.loadingLinksFor.has(campaignId)) {
      return;
    }

    this.loadingLinksFor.add(campaignId);
    this.analyticsService
      .getLinkSummaries(campaignId)
      .pipe(
        catchError(() => of([] as LinkSummary[])),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe(links => {
        this.loadingLinksFor.delete(campaignId);
        this.campaignLinksMap.update(map => ({ ...map, [campaignId]: links }));
      });
  }

  onFieldChange(index: number, subIndex?: number): void {
    const group = this.getTargetLeafGroup(index, subIndex);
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

    this.resetNonEngagementLeaf(group, fieldType, currentOp);
  }

  onOperationChange(index: number, subIndex?: number): void {
    const group = this.getTargetLeafGroup(index, subIndex);
    const fieldVal = group.get('field')?.value ?? 'email';
    if (this.getFieldType(fieldVal) !== 'CampaignEngagement') {
      return;
    }

    const op = group.get('operation')?.value as CriteriaOperation;
    const campaignId = (group.get('campaignId')?.value as string) ?? '';
    if (this.isLinkOperation(op) && campaignId) {
      this.loadLinksForCampaign(campaignId);
    } else if (!this.isLinkOperation(op)) {
      group.get('linkId')?.setValue('');
    }
    this.syncEngagementValue(group);
  }

  onEngagementTargetChange(index: number, clearLink = false, subIndex?: number): void {
    const group = this.getTargetLeafGroup(index, subIndex);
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

  addCriteria(criteria?: Criteria): void {
    if (criteria?.subCriteria && criteria.subCriteria.length > 0) {
      this.addCriteriaGroup(criteria);
      return;
    }
    this.criteriaArray.push(this.createLeafGroup(criteria));
  }

  addCriteriaGroup(groupCriteria?: Criteria): void {
    const subArray = this.fb.array<FormGroup>([]);
    const children = groupCriteria?.subCriteria;
    if (children && children.length > 0) {
      children.forEach(child => subArray.push(this.createLeafGroup(child)));
    } else {
      subArray.push(this.createLeafGroup());
      subArray.push(this.createLeafGroup());
    }

    const group = this.fb.group({
      isGroup: [true],
      segmentOperation: [groupCriteria?.segmentOperation ?? ('Or' as SegmentOperation), Validators.required],
      subCriteria: subArray
    });
    this.criteriaArray.push(group);
  }

  addSubCriteriaToGroup(groupIndex: number, criteria?: Criteria): void {
    this.getGroupSubCriteria(groupIndex).push(this.createLeafGroup(criteria));
  }

  removeSubCriteriaFromGroup(groupIndex: number, subIndex: number): void {
    const subArray = this.getGroupSubCriteria(groupIndex);
    if (subArray.length > 1) {
      subArray.removeAt(subIndex);
    }
  }

  removeCriteria(index: number): void {
    if (this.criteriaArray.length > 1) {
      this.criteriaArray.removeAt(index);
    }
  }

  buildCriteriaPayload(): Criteria {
    const segmentOperation = (this.form.get('segmentOperation')?.value as SegmentOperation) ?? 'And';
    const subCriteria = this.criteriaArray.controls.map(ctrl => this.serializeCriteriaControl(ctrl));
    return { segmentOperation, subCriteria };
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
    const name = String(this.form.get('name')?.value ?? '');
    const criteria = this.buildCriteriaPayload();
    const prompt = this.confirmedSourcePrompt()?.trim();

    if (this.isEditMode && this.data.segment) {
      const request: UpdateSegmentRequest = prompt ? { name, criteria, sourcePrompt: prompt } : { name, criteria };
      this.submitUpdate(this.data.segment.id, request);
      return;
    }

    const request: CreateSegmentRequest = prompt ? { name, criteria, sourcePrompt: prompt } : { name, criteria };
    this.submitCreate(request);
  }

  private loadSchemaFields(): void {
    this.contactsService
      .getSchema()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: schema => {
          const customOptions: SegmentFieldOption[] = (schema?.fields ?? []).map(f => ({
            value: `customFields.${f.type.toLowerCase()}.${f.name}`,
            label: `${f.displayName} (Custom)`,
            type: f.type
          }));
          this.mergeFieldOptions(customOptions);
        }
      });
  }

  private loadEligibleCampaigns(): void {
    this.campaignsService
      .getCampaigns(1, 100)
      .pipe(
        catchError(() => of(null)),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe(result => {
        const eligible = (result?.items ?? []).filter(
          c => c.status === 'Completed' || c.status === 'Running' || c.status === 'Paused'
        );
        const eligibleIds = new Set(eligible.map(c => normalizeGuidD(c.id).toLowerCase()));
        this.campaigns.update(existing => [
          ...eligible,
          ...existing.filter(c => !eligibleIds.has(normalizeGuidD(c.id).toLowerCase()))
        ]);
      });
  }

  private setupPreviewSubscription(): void {
    this.previewTrigger$
      .pipe(
        debounceTime(400),
        switchMap(() => this.fetchPreviewCount()),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe(res => {
        this.previewCount.set(res.contactCount);
        this.isPreviewLoading.set(false);
      });
  }

  private fetchPreviewCount() {
    if (!this.isCriteriaTreeValid()) {
      this.isPreviewLoading.set(false);
      return EMPTY;
    }

    this.isPreviewLoading.set(true);
    return this.segmentsService.previewCount(this.buildCriteriaPayload()).pipe(
      catchError(() => {
        this.isPreviewLoading.set(false);
        return EMPTY;
      })
    );
  }

  private setupCriteriaChangePreview(): void {
    const triggerPreview = (): void => {
      if (!this.suppressPreviewTrigger) {
        this.previewTrigger$.next();
      }
    };

    this.criteriaArray.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(triggerPreview);
    this.form.get('segmentOperation')?.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(triggerPreview);
  }

  private isCriteriaTreeValid(): boolean {
    if (this.criteriaArray.length === 0 || this.criteriaArray.invalid) {
      return false;
    }
    return this.criteriaArray.controls.every(
      ctrl => !this.isGroupControl(ctrl) || this.getSubCriteriaArray(ctrl).length > 0
    );
  }

  private applyAiResponse(
    response: GenerateSegmentCriteriaResponse,
    prompt: string,
    previousSnapshot: SegmentSnapshot
  ): void {
    this.hydrateResolvedCampaigns(response.resolvedCampaigns ?? []);
    this.hydrateResolvedCustomFields(response.resolvedCustomFields ?? []);
    this.undoSnapshot.set(previousSnapshot);

    this.suppressPreviewTrigger = true;
    try {
      this.applySuggestedName(response.suggestedName);
      this.replaceCriteriaTree(response.criteria);
    } finally {
      this.suppressPreviewTrigger = false;
    }

    this.previewCount.set(response.previewContactCount);
    this.isPreviewLoading.set(false);
    this.aiExplanation.set(response.explanation);
    this.aiWarnings.set(response.warnings ?? []);
    this.confirmedSourcePrompt.set(prompt);
    this.isGeneratingAi.set(false);
  }

  private applySuggestedName(suggestedName?: string): void {
    const currentName = String(this.form.get('name')?.value ?? '').trim();
    const shouldReplace =
      currentName.length === 0 || (this.lastAiSuggestedName !== null && currentName === this.lastAiSuggestedName);
    if (shouldReplace && suggestedName) {
      this.form.get('name')?.setValue(suggestedName);
    }
    this.lastAiSuggestedName = suggestedName || null;
  }

  private hydrateResolvedCampaigns(resolvedCampaigns: ResolvedCampaignMetadataItem[]): void {
    if (resolvedCampaigns.length === 0) {
      return;
    }

    const nameFallbacks: Record<string, string> = {};
    const urlFallbacks: Record<string, string> = {};
    const newCampaigns: Campaign[] = [];
    const existingIds = new Set(this.campaigns().map(c => normalizeGuidD(c.id).toLowerCase()));

    for (const rc of resolvedCampaigns) {
      const normalizedId = normalizeGuidD(rc.campaignId);
      const key = normalizedId.toLowerCase();
      nameFallbacks[key] = rc.campaignName;
      if (!existingIds.has(key)) {
        existingIds.add(key);
        newCampaigns.push(this.toSyntheticCampaign(normalizedId, rc));
      }
      this.mergeResolvedLinks(normalizedId, rc, urlFallbacks);
    }

    this.campaignNameFallbacks.update(prev => ({ ...prev, ...nameFallbacks }));
    this.linkUrlFallbacks.update(prev => ({ ...prev, ...urlFallbacks }));
    if (newCampaigns.length > 0) {
      this.campaigns.update(prev => [...prev, ...newCampaigns]);
    }
  }

  private toSyntheticCampaign(id: string, item: ResolvedCampaignMetadataItem): Campaign {
    return {
      id,
      tenantId: '',
      name: item.campaignName,
      templateId: '',
      segmentId: '',
      fromName: '',
      fromEmail: '',
      subject: item.subject ?? '',
      status: 'Completed',
      totalRecipients: 0,
      emailsSent: 0,
      emailsFailed: 0,
      createdAt: ''
    };
  }

  private mergeResolvedLinks(
    campaignId: string,
    item: ResolvedCampaignMetadataItem,
    urlFallbacks: Record<string, string>
  ): void {
    const links = item.links ?? [];
    if (links.length === 0) {
      return;
    }

    const mapped: LinkSummary[] = links.map(link => {
      const normalizedLinkId = normalizeGuidD(link.linkId);
      urlFallbacks[`${campaignId.toLowerCase()}:${normalizedLinkId.toLowerCase()}`] = link.originalUrl;
      return {
        campaignId,
        linkId: normalizedLinkId,
        originalUrl: link.originalUrl,
        totalClicks: 0,
        uniqueClicks: 0
      };
    });

    this.campaignLinksMap.update(prev => {
      const existing = prev[campaignId] ?? [];
      const existingLinkIds = new Set(existing.map(l => normalizeGuidD(l.linkId).toLowerCase()));
      const additions = mapped.filter(l => !existingLinkIds.has(l.linkId.toLowerCase()));
      return { ...prev, [campaignId]: [...existing, ...additions] };
    });
  }

  private hydrateResolvedCustomFields(resolvedFields: ResolvedCustomFieldItem[]): void {
    if (resolvedFields.length === 0) {
      return;
    }

    const incoming: SegmentFieldOption[] = resolvedFields.map(f => ({
      value: f.fieldPath || `customFields.${f.type.toLowerCase()}.${f.name}`,
      label: `${f.displayName} (Custom)`,
      type: f.type
    }));
    this.mergeFieldOptions(incoming);
  }

  private mergeFieldOptions(incoming: SegmentFieldOption[]): void {
    this.fieldOptions.update(existing => {
      const byValue = new Map<string, SegmentFieldOption>(existing.map(opt => [opt.value, opt]));
      for (const opt of incoming) {
        if (!byValue.has(opt.value)) {
          byValue.set(opt.value, opt);
        }
      }
      return Array.from(byValue.values());
    });
  }

  private captureFormSnapshot(): SegmentSnapshot {
    return {
      name: String(this.form.get('name')?.value ?? ''),
      criteria: this.buildCriteriaPayload()
    };
  }

  private initCriteria(): void {
    const sourceCriteria = this.data.segment?.criteria ?? this.data.initialCriteria;
    this.populateCriteriaTree(sourceCriteria);
  }

  private replaceCriteriaTree(sourceCriteria?: Criteria): void {
    this.criteriaArray.clear();
    this.populateCriteriaTree(sourceCriteria);
  }

  private populateCriteriaTree(sourceCriteria?: Criteria): void {
    if (sourceCriteria?.subCriteria && sourceCriteria.subCriteria.length > 0) {
      this.form.get('segmentOperation')?.setValue(sourceCriteria.segmentOperation ?? 'And');
      sourceCriteria.subCriteria.forEach(c => this.addCriteria(c));
      return;
    }

    this.form.get('segmentOperation')?.setValue('And');
    if (sourceCriteria?.field || isEngagementOperation(sourceCriteria?.operation)) {
      this.addCriteria(sourceCriteria);
      return;
    }

    this.addCriteria();
  }

  private createLeafGroup(criteria?: Criteria): FormGroup {
    const isEngagement = isEngagementOperation(criteria?.operation) || criteria?.field === 'campaignEngagement';
    const field = isEngagement ? 'campaignEngagement' : (criteria?.field ?? 'email');
    const operation: CriteriaOperation = criteria?.operation ?? (isEngagement ? 'HasOpenedCampaign' : 'Equals');

    let campaignId = '';
    let linkId = '';
    if (isEngagement) {
      ({ campaignId, linkId } = this.parseEngagementTarget(criteria?.value));
      if (campaignId && this.isLinkOperation(operation)) {
        this.loadLinksForCampaign(campaignId);
      }
    }

    const initialValue = this.computeInitialLeafValue(isEngagement, operation, campaignId, linkId, criteria?.value);
    return this.fb.group({
      isGroup: [false],
      field: [field, Validators.required],
      operation: [operation, Validators.required],
      value: [initialValue, Validators.required],
      campaignId: [campaignId],
      linkId: [linkId]
    });
  }

  private parseEngagementTarget(rawValue?: string): { campaignId: string; linkId: string } {
    const value = rawValue ?? '';
    if (value.includes(':')) {
      const [rawCampaignId, rawLinkId] = value.split(':', 2);
      return { campaignId: normalizeGuidD(rawCampaignId), linkId: normalizeGuidD(rawLinkId) };
    }
    return { campaignId: normalizeGuidD(value), linkId: '' };
  }

  private computeInitialLeafValue(
    isEngagement: boolean,
    operation: CriteriaOperation,
    campaignId: string,
    linkId: string,
    rawValue?: string
  ): string {
    if (!isEngagement) {
      return rawValue ?? '';
    }
    if (this.isLinkOperation(operation)) {
      return campaignId && linkId ? `${campaignId}:${linkId}` : '';
    }
    return campaignId;
  }

  private getSubCriteriaArray(groupControl: AbstractControl): FormArray {
    return groupControl.get('subCriteria') as FormArray;
  }

  private getTargetLeafGroup(index: number, subIndex?: number): FormGroup {
    if (subIndex !== undefined) {
      return this.getGroupSubCriteria(index).at(subIndex) as FormGroup;
    }
    return this.criteriaArray.at(index) as FormGroup;
  }

  private resetNonEngagementLeaf(group: FormGroup, fieldType: SegmentFieldOptionType, prevOp: CriteriaOperation): void {
    group.patchValue({ campaignId: '', linkId: '' });
    if (isEngagementOperation(prevOp)) {
      group.get('value')?.setValue('');
    }
    if (fieldType === 'Boolean') {
      const currentVal = group.get('value')?.value;
      if (currentVal !== 'true' && currentVal !== 'false') {
        group.get('value')?.setValue('true');
      }
    }
  }

  private syncEngagementValue(group: FormGroup): void {
    const op = group.get('operation')?.value as CriteriaOperation;
    const campaignId = (group.get('campaignId')?.value as string) ?? '';
    const linkId = (group.get('linkId')?.value as string) ?? '';
    const syncedValue = this.isLinkOperation(op) ? (campaignId && linkId ? `${campaignId}:${linkId}` : '') : campaignId;
    group.get('value')?.setValue(syncedValue);
  }

  private serializeCriteriaControl(ctrl: AbstractControl): Criteria {
    if (this.isGroupControl(ctrl)) {
      const groupOp = (ctrl.get('segmentOperation')?.value as SegmentOperation) ?? 'Or';
      const subControls = this.getSubCriteriaArray(ctrl).controls;
      return {
        segmentOperation: groupOp,
        subCriteria: subControls.map(sub => this.serializeLeafGroup(sub as FormGroup))
      };
    }
    return this.serializeLeafGroup(ctrl as FormGroup);
  }

  private serializeLeafGroup(group: FormGroup): Criteria {
    const field = (group.get('field')?.value as string) ?? 'email';
    const operation = (group.get('operation')?.value as CriteriaOperation) ?? 'Equals';
    if (field === 'campaignEngagement') {
      const campaignId = (group.get('campaignId')?.value as string) ?? '';
      const linkId = (group.get('linkId')?.value as string) ?? '';
      const value = campaignId && linkId && this.isLinkOperation(operation) ? `${campaignId}:${linkId}` : campaignId;
      return { field: 'id', operation, value };
    }
    return { field, operation, value: String(group.get('value')?.value ?? '') };
  }

  private submitUpdate(segmentId: string, request: UpdateSegmentRequest): void {
    this.segmentsService
      .updateSegment(segmentId, request)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: segment => {
          this.isSubmitting.set(false);
          this.dialogRef.close(segment);
        },
        error: err => {
          this.isSubmitting.set(false);
          this.notifications.error(this.extractErrorMessage(err, 'Failed to update segment'));
        }
      });
  }

  private submitCreate(request: CreateSegmentRequest): void {
    this.segmentsService
      .createSegment(request)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: segment => {
          this.isSubmitting.set(false);
          this.dialogRef.close(segment);
        },
        error: err => {
          this.isSubmitting.set(false);
          this.notifications.error(this.extractErrorMessage(err, 'Failed to create segment'));
        }
      });
  }

  private extractErrorMessage(err: unknown, fallback: string): string {
    if (typeof err === 'object' && err !== null && 'error' in err) {
      const body = (err as { error?: { detail?: unknown; title?: unknown } }).error;
      if (typeof body?.detail === 'string' && body.detail.trim()) {
        return body.detail;
      }
      if (typeof body?.title === 'string' && body.title.trim()) {
        return body.title;
      }
    }
    return fallback;
  }
}
