import { provideZonelessChangeDetection } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { Subject } from 'rxjs';
import { ExportJobSnapshot, ExportProgressDialogData } from './export-job.model';
import { ExportProgressDialogComponent } from './export-progress-dialog.component';

function buildSnapshot(overrides: Partial<ExportJobSnapshot> = {}): ExportJobSnapshot {
  return {
    jobId: 'job-1',
    tenantId: 'tenant-1',
    status: 'Queued',
    processedRows: 0,
    totalRows: 200,
    fileName: null,
    contentType: null,
    fileSizeBytes: null,
    errorMessage: null,
    createdAt: '2026-11-29T12:00:00Z',
    completedAt: null,
    expiresAt: null,
    downloadUrl: null,
    ...overrides
  };
}

describe('ExportProgressDialogComponent', () => {
  let stream$: Subject<ExportJobSnapshot>;
  let onDownloadSpy: ReturnType<typeof vi.fn<(snapshot: ExportJobSnapshot) => void>>;
  let closeSpy: ReturnType<typeof vi.fn>;

  beforeEach(async () => {
    stream$ = new Subject<ExportJobSnapshot>();
    onDownloadSpy = vi.fn<(snapshot: ExportJobSnapshot) => void>();
    closeSpy = vi.fn();

    const data: ExportProgressDialogData = {
      title: 'Export Contacts (CSV)',
      stream$: stream$.asObservable(),
      onDownload: onDownloadSpy
    };

    await TestBed.configureTestingModule({
      imports: [ExportProgressDialogComponent],
      providers: [
        provideZonelessChangeDetection(),
        provideNoopAnimations(),
        { provide: MAT_DIALOG_DATA, useValue: data },
        { provide: MatDialogRef, useValue: { close: closeSpy } }
      ]
    }).compileComponents();
  });

  it('tracks live progress, auto-triggers download once on Completed, and supports Download Again', () => {
    const fixture = TestBed.createComponent(ExportProgressDialogComponent);
    const component = fixture.componentInstance;
    fixture.detectChanges();

    expect(component.status()).toBe('Queued');
    expect(component.progressMode()).toBe('indeterminate');

    stream$.next(buildSnapshot({ status: 'Processing', processedRows: 100, totalRows: 200 }));
    fixture.detectChanges();

    expect(component.status()).toBe('Processing');
    expect(component.progressMode()).toBe('determinate');
    expect(component.progressPercent()).toBe(50);

    const completed = buildSnapshot({
      status: 'Completed',
      processedRows: 200,
      totalRows: 200,
      fileName: 'contacts.csv',
      fileSizeBytes: 15360,
      downloadUrl: '/api/contacts/exports/job-1/download?sig=ok'
    });
    stream$.next(completed);
    fixture.detectChanges();

    expect(component.isCompleted()).toBe(true);
    expect(component.progressPercent()).toBe(100);
    expect(component.formattedFileSize()).toBe('15.0 KB');
    expect(onDownloadSpy).toHaveBeenCalledTimes(1);
    expect(onDownloadSpy).toHaveBeenCalledWith(completed);

    component.downloadAgain();
    expect(onDownloadSpy).toHaveBeenCalledTimes(2);

    component.close();
    expect(closeSpy).toHaveBeenCalledTimes(1);
  });

  it('renders error state when stream emits Failed snapshot or errors', () => {
    const fixture = TestBed.createComponent(ExportProgressDialogComponent);
    const component = fixture.componentInstance;
    fixture.detectChanges();

    stream$.next(buildSnapshot({ status: 'Failed', errorMessage: 'Disk full' }));
    fixture.detectChanges();

    expect(component.isFailed()).toBe(true);
    expect(component.errorMessage()).toBe('Disk full');
    expect(onDownloadSpy).not.toHaveBeenCalled();

    stream$.error(new Error('Stream dropped'));
    fixture.detectChanges();

    expect(component.isFailed()).toBe(true);
    expect(component.errorMessage()).toBe('Stream dropped');
  });
});
