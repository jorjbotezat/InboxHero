import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatChipsModule } from '@angular/material/chips';
import { ExportJobSnapshot, ExportJobStatus, ExportProgressDialogData } from './export-job.model';

function formatFileSize(bytes: number | null): string | null {
  if (bytes === null || bytes < 0) {
    return null;
  }
  if (bytes < 1024) {
    return `${bytes} B`;
  }
  const kb = bytes / 1024;
  if (kb < 1024) {
    return `${kb.toFixed(1)} KB`;
  }
  const mb = kb / 1024;
  return `${mb.toFixed(2)} MB`;
}

@Component({
  selector: 'app-export-progress-dialog',
  standalone: true,
  imports: [
    DecimalPipe,
    MatDialogModule,
    MatButtonModule,
    MatIconModule,
    MatProgressBarModule,
    MatChipsModule
  ],
  templateUrl: './export-progress-dialog.component.html',
  styleUrl: './export-progress-dialog.component.scss'
})
export class ExportProgressDialogComponent implements OnInit {
  private readonly dialogRef = inject(MatDialogRef<ExportProgressDialogComponent>);
  private readonly destroyRef = inject(DestroyRef);
  readonly data = inject<ExportProgressDialogData>(MAT_DIALOG_DATA);

  readonly snapshot = signal<ExportJobSnapshot | null>(null);
  readonly streamError = signal<string | null>(null);

  private hasTriggeredAutoDownload = false;

  readonly status = computed<ExportJobStatus>(() => {
    if (this.streamError()) {
      return 'Failed';
    }
    return this.snapshot()?.status ?? 'Queued';
  });

  readonly isCompleted = computed(() => this.status() === 'Completed');

  readonly isFailed = computed(
    () => this.status() === 'Failed' || this.status() === 'Expired'
  );

  readonly isInProgress = computed(() => !this.isCompleted() && !this.isFailed());

  readonly progressPercent = computed<number | null>(() => {
    if (this.isCompleted()) {
      return 100;
    }

    const current = this.snapshot();
    if (!current || current.totalRows === null || current.totalRows <= 0) {
      return null;
    }

    return Math.min(100, Math.round((current.processedRows / current.totalRows) * 100));
  });

  readonly progressMode = computed<'determinate' | 'indeterminate'>(() =>
    this.progressPercent() === null ? 'indeterminate' : 'determinate'
  );

  readonly errorMessage = computed<string | null>(() => {
    const connectionError = this.streamError();
    if (connectionError) {
      return connectionError;
    }

    const current = this.snapshot();
    if (current?.errorMessage) {
      return current.errorMessage;
    }

    if (current?.status === 'Expired') {
      return 'This export has expired. Please start a new export.';
    }

    if (current?.status === 'Failed') {
      return 'The export failed unexpectedly. Please try again.';
    }

    return null;
  });

  readonly formattedFileSize = computed(() =>
    formatFileSize(this.snapshot()?.fileSizeBytes ?? null)
  );

  readonly statusChipClass = computed(() => `status-chip status-${this.status().toLowerCase()}`);

  ngOnInit(): void {
    this.data.stream$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: snap => {
          this.snapshot.set(snap);
          if (snap.status === 'Completed' && snap.downloadUrl && !this.hasTriggeredAutoDownload) {
            this.hasTriggeredAutoDownload = true;
            this.data.onDownload(snap);
          }
        },
        error: (err: unknown) => {
          const message =
            err instanceof Error ? err.message : 'Connection lost while tracking export progress.';
          this.streamError.set(message);
        }
      });
  }

  downloadAgain(): void {
    const current = this.snapshot();
    if (current?.downloadUrl) {
      this.data.onDownload(current);
    }
  }

  close(): void {
    this.dialogRef.close();
  }
}
