import { Component, inject, signal, OnDestroy } from '@angular/core';
import { MatStepperModule } from '@angular/material/stepper';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatCardModule } from '@angular/material/card';
import { MatSelectModule } from '@angular/material/select';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { MatChipsModule } from '@angular/material/chips';
import { ReactiveFormsModule, FormBuilder, FormGroup } from '@angular/forms';
import { Router } from '@angular/router';
import { interval, Subscription } from 'rxjs';
import { switchMap, takeWhile } from 'rxjs/operators';
import { ContactsService } from '../contacts.service';
import { NotificationService } from '../../../shared/services/notification.service';
import {
  DuplicateStrategy,
  ImportJobResponse,
  UploadImportFileResponse,
  CONTACT_STANDARD_FIELDS,
  ContactSchema
} from '../models/contact.model';

@Component({
  selector: 'app-import-wizard',
  standalone: true,
  imports: [
    MatStepperModule,
    MatButtonModule,
    MatIconModule,
    MatCardModule,
    MatSelectModule,
    MatFormFieldModule,
    MatProgressBarModule,
    MatTableModule,
    MatChipsModule,
    ReactiveFormsModule
  ],
  templateUrl: './import-wizard.component.html',
  styleUrl: './import-wizard.component.scss'
})
export class ImportWizardComponent implements OnDestroy {
  private readonly contactsService = inject(ContactsService);
  private readonly notifications = inject(NotificationService);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder);
  private pollingSubscription?: Subscription;

  // Step 1: Upload
  selectedFile = signal<File | null>(null);
  isUploading = signal(false);

  // Step 2: Map Fields
  uploadResult = signal<UploadImportFileResponse | null>(null);
  schema = signal<ContactSchema | null>(null);
  mappingForm: FormGroup = this.fb.group({});
  standardFields = CONTACT_STANDARD_FIELDS;

  // Step 3: Options
  duplicateStrategy = signal<DuplicateStrategy>('Update');

  // Step 4: Progress
  importJob = signal<ImportJobResponse | null>(null);
  isStarting = signal(false);
  isPolling = signal(false);

  ngOnDestroy(): void {
    this.pollingSubscription?.unsubscribe();
  }

  // Step 1 handlers
  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    if (input.files && input.files.length > 0) {
      this.selectedFile.set(input.files[0]);
    }
  }

  onDrop(event: DragEvent): void {
    event.preventDefault();
    const file = event.dataTransfer?.files[0];
    if (file) {
      this.selectedFile.set(file);
    }
  }

  onDragOver(event: DragEvent): void {
    event.preventDefault();
  }

  uploadFile(): void {
    const file = this.selectedFile();
    if (!file) {
      return;
    }
    this.isUploading.set(true);
    this.contactsService.uploadImportFile(file).subscribe({
      next: (result) => {
        this.uploadResult.set(result);
        this.buildMappingForm(result.headers);
        this.loadSchema();
        this.isUploading.set(false);
      },
      error: () => {
        this.isUploading.set(false);
      }
    });
  }

  private buildMappingForm(headers: string[]): void {
    const group: Record<string, unknown> = {};
    headers.forEach(header => {
      const autoMatch = this.standardFields.find(
        f => f.value.toLowerCase() === header.toLowerCase()
      );
      group[header] = [autoMatch?.value ?? ''];
    });
    this.mappingForm = this.fb.group(group);
  }

  private loadSchema(): void {
    this.contactsService.getSchema().subscribe(schema => {
      this.schema.set(schema);
    });
  }

  getAvailableTargetFields(): { value: string; label: string }[] {
    const schema = this.schema();
    const fields: { value: string; label: string }[] = [...this.standardFields];
    if (schema) {
      schema.fieldDefinitions.forEach(f => {
        fields.push({ value: f.name, label: `${f.name} (custom)` });
      });
    }
    return fields;
  }

  get csvHeaders(): string[] {
    return this.uploadResult()?.headers ?? [];
  }

  // Step 3 handlers
  setDuplicateStrategy(strategy: DuplicateStrategy): void {
    this.duplicateStrategy.set(strategy);
  }

  // Step 4 handler
  startImport(): void {
    const uploadResult = this.uploadResult();
    if (!uploadResult) {
      return;
    }

    const mappingValues = this.mappingForm.value as Record<string, string>;
    const columnMappings: Record<string, string> = {};
    Object.entries(mappingValues).forEach(([col, target]) => {
      if (target) {
        columnMappings[col] = target;
      }
    });

    if (!Object.values(columnMappings).includes('Email')) {
      this.notifications.error('You must map at least one column to "Email".');
      return;
    }

    this.isStarting.set(true);
    this.contactsService.startImport({
      jobId: uploadResult.jobId,
      columnMappings,
      duplicateStrategy: this.duplicateStrategy()
    }).subscribe({
      next: (job) => {
        this.importJob.set(job);
        this.isStarting.set(false);
        this.startPolling(job.id);
      },
      error: () => {
        this.isStarting.set(false);
      }
    });
  }

  private startPolling(jobId: string): void {
    this.isPolling.set(true);
    this.pollingSubscription = interval(2000).pipe(
      switchMap(() => this.contactsService.getImportStatus(jobId)),
      takeWhile(job => job.status === 'Processing' || job.status === 'Uploaded', true)
    ).subscribe({
      next: (job) => {
        this.importJob.set(job);
        if (job.status === 'Completed' || job.status === 'Failed') {
          this.isPolling.set(false);
          if (job.status === 'Completed') {
            this.notifications.success(`Import completed: ${job.processedRows} contacts imported.`);
          }
        }
      },
      error: () => {
        this.isPolling.set(false);
      }
    });
  }

  downloadErrors(): void {
    const job = this.importJob();
    if (!job) {
      return;
    }
    this.contactsService.getImportErrors(job.id).subscribe(blob => {
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = `import-errors-${job.id}.csv`;
      a.click();
      URL.revokeObjectURL(url);
    });
  }

  getProgressPercent(): number {
    const job = this.importJob();
    if (!job || job.totalRows === 0) {
      return 0;
    }
    return Math.round(((job.processedRows + job.skippedRows + job.errorCount) / job.totalRows) * 100);
  }

  navigateToContacts(): void {
    this.router.navigate(['/contacts']);
  }
}
