import { Component, DestroyRef, computed, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatSelectModule } from '@angular/material/select';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatRadioModule } from '@angular/material/radio';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { Subscription } from 'rxjs';
import { ContactsService } from '../contacts.service';
import { NotificationService } from '../../../shared/services/notification.service';
import {
  AnalyzeCsvImportResponse,
  ContactFieldType,
  CsvColumnMappingItem,
  CsvConflictResolutionAction,
  CsvImportConflictRowItem,
  CsvImportJobResponse,
  CsvImportProgressResponse,
  DuplicateHandlingMode
} from '../models/contact.model';

export type ImportWizardStep = 'upload' | 'mapping' | 'progress' | 'conflicts' | 'summary';

interface StandardFieldOption {
  value: string;
  label: string;
}

@Component({
  selector: 'app-contact-csv-import-dialog',
  standalone: true,
  imports: [
    FormsModule,
    MatDialogModule,
    MatButtonModule,
    MatIconModule,
    MatSelectModule,
    MatFormFieldModule,
    MatInputModule,
    MatRadioModule,
    MatCheckboxModule,
    MatProgressBarModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    MatButtonToggleModule
  ],
  templateUrl: './contact-csv-import-dialog.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './contact-csv-import-dialog.component.scss'
})
export class ContactCsvImportDialogComponent {
  private contactsService = inject(ContactsService);
  private notifications = inject(NotificationService);
  private destroyRef = inject(DestroyRef);
  dialogRef = inject(MatDialogRef<ContactCsvImportDialogComponent>);

  private sseSubscription: Subscription | null = null;

  step = signal<ImportWizardStep>('upload');
  isDragOver = signal(false);
  selectedFile = signal<File | null>(null);
  errorMessage = signal<string | null>(null);

  isAnalyzing = signal(false);
  isStaging = signal(false);
  isLoadingConflicts = signal(false);
  isResolving = signal(false);

  analysis = signal<AnalyzeCsvImportResponse | null>(null);
  mappings = signal<CsvColumnMappingItem[]>([]);
  duplicateHandlingMode = signal<DuplicateHandlingMode>('AskPerContact');
  createMissingCustomFields = signal(true);

  job = signal<CsvImportJobResponse | null>(null);
  progress = signal<CsvImportProgressResponse | null>(null);
  conflicts = signal<CsvImportConflictRowItem[]>([]);
  decisions = signal<Record<number, CsvConflictResolutionAction>>({});
  hasCompletedWork = signal(false);

  readonly standardFields: StandardFieldOption[] = [
    { value: 'email', label: 'Email (Required)' },
    { value: 'firstName', label: 'First Name' },
    { value: 'lastName', label: 'Last Name' },
    { value: 'phoneNumber', label: 'Phone Number' },
    { value: 'company', label: 'Company' },
    { value: 'jobTitle', label: 'Job Title' }
  ];

  readonly fieldTypes: { value: ContactFieldType; label: string }[] = [
    { value: 'String', label: 'Text' },
    { value: 'Number', label: 'Number' },
    { value: 'Date', label: 'Date' },
    { value: 'Boolean', label: 'Boolean' }
  ];

  readonly duplicateModes: { value: DuplicateHandlingMode; title: string; subtitle: string }[] = [
    {
      value: 'AskPerContact',
      title: 'Ask me for each duplicate (Review Conflicts)',
      subtitle: 'Pause duplicate emails so you can Skip, Merge, or Replace each one side-by-side.'
    },
    {
      value: 'SkipAll',
      title: 'Skip duplicates',
      subtitle: 'Keep existing contacts untouched and only import new email addresses.'
    },
    {
      value: 'MergeAll',
      title: 'Merge (fill empty fields only)',
      subtitle: 'Preserve existing contact values and populate only blank fields from the CSV.'
    },
    {
      value: 'ReplaceAll',
      title: 'Replace existing',
      subtitle: 'Overwrite existing contact fields with non-empty values from the CSV.'
    }
  ];

  hasEmailMapping = computed(() =>
    this.mappings().some(m => m.targetKind === 'StandardField' && m.targetFieldName?.toLowerCase() === 'email')
  );

  progressPercent = computed(() => {
    const p = this.progress();
    if (!p || p.totalRows <= 0) {
      return 0;
    }
    return Math.min(100, Math.round((p.processedRows / p.totalRows) * 100));
  });

  resolvedCount = computed(() => Object.keys(this.decisions()).length);

  constructor() {
    this.destroyRef.onDestroy(() => {
      this.cleanupSse();
    });
  }

  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0] ?? null;
    this.selectFile(file);
  }

  onDragOver(event: DragEvent): void {
    event.preventDefault();
    event.stopPropagation();
    this.isDragOver.set(true);
  }

  onDragLeave(event: DragEvent): void {
    event.preventDefault();
    event.stopPropagation();
    this.isDragOver.set(false);
  }

  onDrop(event: DragEvent): void {
    event.preventDefault();
    event.stopPropagation();
    this.isDragOver.set(false);
    const file = event.dataTransfer?.files?.[0] ?? null;
    this.selectFile(file);
  }

  private selectFile(file: File | null): void {
    this.errorMessage.set(null);
    if (!file) {
      return;
    }

    if (!file.name.toLowerCase().endsWith('.csv')) {
      this.errorMessage.set('Please select a valid .csv file.');
      return;
    }

    this.selectedFile.set(file);
  }

  analyzeFile(): void {
    const file = this.selectedFile();
    if (!file || this.isAnalyzing()) {
      return;
    }

    this.errorMessage.set(null);
    this.isAnalyzing.set(true);

    this.contactsService.analyzeCsvImport(file).subscribe({
      next: res => {
        this.isAnalyzing.set(false);
        this.analysis.set(res);
        this.mappings.set(res.proposedMappings.map(m => ({ ...m })));
        this.step.set('mapping');
      },
      error: err => {
        this.isAnalyzing.set(false);
        const detail = err?.error?.detail || err?.error?.title || 'Failed to analyze CSV file.';
        this.errorMessage.set(detail);
      }
    });
  }

  getSelectValue(mapping: CsvColumnMappingItem): string {
    if (mapping.targetKind === 'Ignore') {
      return 'ignore';
    }
    if (mapping.targetKind === 'StandardField' && mapping.targetFieldName) {
      return `std:${mapping.targetFieldName}`;
    }
    if (mapping.targetKind === 'ExistingCustomField' && mapping.targetFieldName) {
      return `custom:${mapping.targetFieldName}`;
    }
    return 'new';
  }

  onTargetSelectionChange(index: number, value: string): void {
    const updated = [...this.mappings()];
    const current = { ...updated[index] };

    if (value === 'ignore') {
      current.targetKind = 'Ignore';
      current.targetFieldName = null;
      current.suggestedFieldType = null;
    } else if (value.startsWith('std:')) {
      current.targetKind = 'StandardField';
      current.targetFieldName = value.substring(4);
      current.suggestedFieldType = null;
    } else if (value.startsWith('custom:')) {
      const fieldName = value.substring(7);
      const existing = this.analysis()?.existingCustomFields.find(f => f.name === fieldName);
      current.targetKind = 'ExistingCustomField';
      current.targetFieldName = fieldName;
      current.suggestedFieldType = existing?.type ?? 'String';
    } else if (value === 'new') {
      current.targetKind = 'NewCustomField';
      current.targetFieldName = current.targetFieldName || this.toSlug(current.csvHeader);
      current.suggestedFieldType = current.suggestedFieldType ?? 'String';
    }

    updated[index] = current;
    this.mappings.set(updated);
  }

  onNewFieldNameChange(index: number, name: string): void {
    const updated = [...this.mappings()];
    updated[index] = {
      ...updated[index],
      targetFieldName: name
    };
    this.mappings.set(updated);
  }

  onNewFieldTypeChange(index: number, type: ContactFieldType): void {
    const updated = [...this.mappings()];
    updated[index] = {
      ...updated[index],
      suggestedFieldType: type
    };
    this.mappings.set(updated);
  }

  getConfidenceBadgeClass(confidence: number): string {
    if (confidence >= 0.85) {
      return 'confidence-high';
    }
    if (confidence >= 0.65) {
      return 'confidence-medium';
    }
    return 'confidence-low';
  }

  formatConfidence(confidence: number): string {
    return `${Math.round(confidence * 100)}%`;
  }

  startImport(): void {
    const file = this.selectedFile();
    if (!file || !this.hasEmailMapping() || this.isStaging()) {
      return;
    }

    this.errorMessage.set(null);
    this.isStaging.set(true);

    this.contactsService.stageCsvImport(file, {
      duplicateHandlingMode: this.duplicateHandlingMode(),
      mappings: this.mappings(),
      createMissingCustomFields: this.createMissingCustomFields()
    }).subscribe({
      next: jobResponse => this.onJobStaged(jobResponse),
      error: err => {
        this.isStaging.set(false);
        this.errorMessage.set(err?.error?.detail || err?.error?.title || 'Failed to start CSV import.');
      }
    });
  }

  private onJobStaged(jobResponse: CsvImportJobResponse): void {
    this.isStaging.set(false);
    this.hasCompletedWork.set(true);
    this.job.set(jobResponse);
    this.progress.set({ ...jobResponse, updatedAt: jobResponse.createdAt });
    this.step.set('progress');
    this.subscribeToProgress(jobResponse.jobId);
  }

  private subscribeToProgress(jobId: string): void {
    this.cleanupSse();

    this.sseSubscription = this.contactsService.streamCsvImportProgress(jobId).subscribe({
      next: update => this.handleProgressUpdate(jobId, update),
      error: () => this.pollJobFallback(jobId)
    });
  }

  private handleProgressUpdate(jobId: string, update: CsvImportProgressResponse): void {
    this.progress.set(update);

    if (update.status === 'AwaitingConflictResolution') {
      this.cleanupSse();
      this.loadConflicts(jobId);
    } else if (update.status === 'Completed') {
      this.cleanupSse();
      if (update.conflictCount > 0) {
        this.loadConflicts(jobId);
      } else {
        this.step.set('summary');
      }
    } else if (update.status === 'Failed') {
      this.cleanupSse();
      this.errorMessage.set(update.errorMessage || 'Import job failed.');
    } else if (update.status === 'Expired') {
      this.cleanupSse();
      this.errorMessage.set('Import job expired before conflicts were resolved.');
    }
  }

  private pollJobFallback(jobId: string): void {
    this.contactsService.getCsvImportJob(jobId).subscribe(latest => {
      this.progress.set({ ...latest, updatedAt: latest.completedAt ?? latest.createdAt });
    });
  }

  private loadConflicts(jobId: string): void {
    this.isLoadingConflicts.set(true);
    this.contactsService.getCsvImportConflicts(jobId, 1, 200).subscribe({
      next: res => {
        this.isLoadingConflicts.set(false);
        this.conflicts.set(res.conflicts);

        const defaultDecisions: Record<number, CsvConflictResolutionAction> = {};
        for (const row of res.conflicts) {
          defaultDecisions[row.rowNumber] = 'Merge';
        }
        this.decisions.set(defaultDecisions);
        this.step.set('conflicts');
      },
      error: () => {
        this.isLoadingConflicts.set(false);
        this.notifications.error('Failed to load duplicate conflicts.');
      }
    });
  }

  setRowDecision(rowNumber: number, action: CsvConflictResolutionAction): void {
    this.decisions.update(current => ({
      ...current,
      [rowNumber]: action
    }));
  }

  applyAllDecisions(action: CsvConflictResolutionAction): void {
    const updated: Record<number, CsvConflictResolutionAction> = {};
    for (const row of this.conflicts()) {
      updated[row.rowNumber] = action;
    }
    this.decisions.set(updated);
  }

  submitConflictResolutions(): void {
    const currentJob = this.job() ?? this.progress();
    if (!currentJob || this.isResolving()) {
      return;
    }

    this.isResolving.set(true);
    const decisionList = Object.entries(this.decisions()).map(([rowNum, action]) => ({
      rowNumber: Number(rowNum),
      action
    }));

    this.contactsService.resolveCsvImportConflicts(currentJob.jobId, {
      decisions: decisionList
    }).subscribe({
      next: finalJob => {
        this.isResolving.set(false);
        this.job.set(finalJob);
        this.progress.set({
          ...finalJob,
          updatedAt: finalJob.completedAt ?? finalJob.createdAt
        });
        this.step.set('summary');
        this.notifications.success('Conflicts resolved and import completed.');
      },
      error: err => {
        this.isResolving.set(false);
        const detail = err?.error?.detail || err?.error?.title || 'Failed to resolve conflicts.';
        this.errorMessage.set(detail);
      }
    });
  }

  getCustomFieldKeys(row: CsvImportConflictRowItem): string[] {
    const keys = new Set<string>();
    Object.keys(row.existingContact?.customFields ?? {}).forEach(k => keys.add(k));
    Object.keys(row.incomingContact?.customFields ?? {}).forEach(k => keys.add(k));
    return Array.from(keys);
  }

  isFieldDifferent(existingVal?: string | null, incomingVal?: string | null): boolean {
    const a = (existingVal ?? '').trim();
    const b = (incomingVal ?? '').trim();
    return b.length > 0 && a !== b;
  }

  backToUpload(): void {
    this.step.set('upload');
    this.errorMessage.set(null);
  }

  closeDialog(): void {
    this.cleanupSse();
    this.dialogRef.close(this.hasCompletedWork());
  }

  private cleanupSse(): void {
    if (this.sseSubscription) {
      this.sseSubscription.unsubscribe();
      this.sseSubscription = null;
    }
  }

  private toSlug(header: string): string {
    const normalized = this.collapseToUnderscores(header.trim().toLowerCase());
    const trimmed = this.trimBoundaryUnderscoresAndLeadingDigits(normalized);
    return trimmed ? trimmed.substring(0, 64) : 'custom_field';
  }

  private collapseToUnderscores(value: string): string {
    let result = '';
    let prevUnderscore = false;
    for (const ch of value) {
      const isAlphaNum = (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9');
      if (isAlphaNum) {
        result += ch;
        prevUnderscore = false;
      } else if (!prevUnderscore) {
        result += '_';
        prevUnderscore = true;
      }
    }
    return result;
  }

  private trimBoundaryUnderscoresAndLeadingDigits(value: string): string {
    let start = 0;
    while (start < value.length && (value[start] === '_' || (value[start] >= '0' && value[start] <= '9'))) {
      start++;
    }
    let end = value.length;
    while (end > start && value[end - 1] === '_') {
      end--;
    }
    return value.slice(start, end);
  }
}
