import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { MatDialog } from '@angular/material/dialog';
import { AuthService } from '../../core/auth/auth.service';
import { NotificationService } from '../services/notification.service';
import { environment } from '../../../environments/environment';
import { ExportJobSnapshot, ExportProgressDialogData } from './export-job.model';
import { ExportProgressDialogComponent } from './export-progress-dialog.component';
import { ExportRunnerService } from './export-runner.service';

function createSnapshot(overrides: Partial<ExportJobSnapshot> = {}): ExportJobSnapshot {
  return {
    jobId: 'job-123',
    tenantId: 'tenant-1',
    status: 'Processing',
    processedRows: 50,
    totalRows: 100,
    fileName: 'contacts.csv',
    contentType: 'text/csv',
    fileSizeBytes: 2048,
    errorMessage: null,
    createdAt: '2026-11-29T12:00:00Z',
    completedAt: null,
    expiresAt: null,
    downloadUrl: null,
    ...overrides
  };
}

function createSseResponse(chunks: string[], status = 200, statusText = 'OK'): Response {
  const encoder = new TextEncoder();
  const stream = new ReadableStream<Uint8Array>({
    start(controller) {
      for (const chunk of chunks) {
        controller.enqueue(encoder.encode(chunk));
      }
      controller.close();
    }
  });

  return new Response(stream, {
    status,
    statusText,
    headers: { 'Content-Type': 'text/event-stream' }
  });
}

describe('ExportRunnerService', () => {
  let service: ExportRunnerService;
  let httpTesting: HttpTestingController;
  let dialogOpenSpy: ReturnType<typeof vi.fn>;
  let notificationErrorSpy: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    dialogOpenSpy = vi.fn();
    notificationErrorSpy = vi.fn();

    TestBed.configureTestingModule({
      providers: [
        ExportRunnerService,
        provideHttpClient(),
        provideHttpClientTesting(),
        {
          provide: MatDialog,
          useValue: { open: dialogOpenSpy }
        },
        {
          provide: AuthService,
          useValue: {
            getAccessToken: () => 'jwt-token-abc',
            currentTenantId: () => 'tenant-42'
          }
        },
        {
          provide: NotificationService,
          useValue: {
            error: notificationErrorSpy,
            success: vi.fn(),
            warning: vi.fn(),
            info: vi.fn()
          }
        }
      ]
    });

    service = TestBed.inject(ExportRunnerService);
    httpTesting = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpTesting.verify();
    vi.restoreAllMocks();
  });

  it('normalizes relative and full API URLs without duplicating /api', () => {
    expect(service.toRelativeApiPath('/api/contacts/export/csv')).toBe('/contacts/export/csv');
    expect(service.toRelativeApiPath('/contacts/export/csv')).toBe('/contacts/export/csv');
    expect(service.toRelativeApiPath('contacts/export/csv')).toBe('/contacts/export/csv');
    expect(service.toRelativeApiPath('https://cdn.example.com/file.csv')).toBe(
      'https://cdn.example.com/file.csv'
    );

    expect(service.resolveApiUrl('/api/contacts/exports/1/download?sig=abc')).toBe(
      `${environment.apiUrl}/contacts/exports/1/download?sig=abc`
    );
    expect(service.resolveApiUrl('/contacts/exports/1/stream')).toBe(
      `${environment.apiUrl}/contacts/exports/1/stream`
    );
    expect(service.resolveApiUrl('https://cdn.example.com/file.csv')).toBe(
      'https://cdn.example.com/file.csv'
    );
  });

  it('POSTs startUrl and opens ExportProgressDialogComponent with job stream', () => {
    service.startExport({
      startUrl: '/api/contacts/export/csv',
      streamUrlForJob: jobId => `/api/contacts/exports/${jobId}/stream`,
      title: 'Export Contacts (CSV)'
    });

    const req = httpTesting.expectOne('/contacts/export/csv');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({});
    req.flush({ jobId: 'job-999' });

    expect(dialogOpenSpy).toHaveBeenCalledTimes(1);
    const [component, config] = dialogOpenSpy.mock.calls[0] as [
      typeof ExportProgressDialogComponent,
      { data: ExportProgressDialogData }
    ];
    expect(component).toBe(ExportProgressDialogComponent);
    expect(config.data.title).toBe('Export Contacts (CSV)');
    expect(config.data.stream$).toBeDefined();
    expect(typeof config.data.onDownload).toBe('function');
  });

  it('shows error notification and skips dialog when start response has no jobId', () => {
    service.startExport({
      startUrl: '/api/contacts/export/csv',
      streamUrlForJob: jobId => `/api/contacts/exports/${jobId}/stream`,
      title: 'Export Contacts (CSV)'
    });

    const req = httpTesting.expectOne('/contacts/export/csv');
    req.flush({});

    expect(dialogOpenSpy).not.toHaveBeenCalled();
    expect(notificationErrorSpy).toHaveBeenCalledWith(
      'Failed to start export: missing job ID.'
    );
  });

  it('streams SSE snapshots with Bearer + X-Tenant-Id headers and completes on Completed', async () => {
    const processing = createSnapshot({ status: 'Processing', processedRows: 25, totalRows: 100 });
    const completed = createSnapshot({
      status: 'Completed',
      processedRows: 100,
      totalRows: 100,
      downloadUrl: '/api/contacts/exports/job-123/download?expires=999&sig=xyz'
    });

    const fetchSpy = vi
      .spyOn(globalThis, 'fetch')
      .mockResolvedValue(
        createSseResponse([
          `: keep-alive\n\ndata: ${JSON.stringify(processing)}\n\n`,
          `data: ${JSON.stringify(completed)}\n\n`
        ])
      );

    const received: ExportJobSnapshot[] = [];
    await new Promise<void>((resolve, reject) => {
      service.streamExportProgress('/api/contacts/exports/job-123/stream').subscribe({
        next: snap => received.push(snap),
        error: err => reject(err),
        complete: () => resolve()
      });
    });

    expect(fetchSpy).toHaveBeenCalledTimes(1);
    const [calledUrl, init] = fetchSpy.mock.calls[0];
    expect(calledUrl).toBe(`${environment.apiUrl}/contacts/exports/job-123/stream`);
    expect(init?.headers).toEqual({
      Accept: 'text/event-stream',
      Authorization: 'Bearer jwt-token-abc',
      'X-Tenant-Id': 'tenant-42'
    });

    expect(received).toEqual([processing, completed]);
    expect(notificationErrorSpy).not.toHaveBeenCalled();
  });

  it('notifies error and completes when stream emits Failed snapshot', async () => {
    const failed = createSnapshot({
      status: 'Failed',
      errorMessage: 'Elasticsearch cluster unavailable'
    });

    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      createSseResponse([`data: ${JSON.stringify(failed)}\n\n`])
    );

    const received: ExportJobSnapshot[] = [];
    await new Promise<void>((resolve, reject) => {
      service.streamExportProgress('/api/contacts/exports/job-123/stream').subscribe({
        next: snap => received.push(snap),
        error: err => reject(err),
        complete: () => resolve()
      });
    });

    expect(received).toEqual([failed]);
    expect(notificationErrorSpy).toHaveBeenCalledWith('Elasticsearch cluster unavailable');
  });

  it('notifies error and errors observable on 404 SSE response', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(null, { status: 404, statusText: 'Not Found' })
    );

    const error = await new Promise<Error>(resolve => {
      service.streamExportProgress('/api/contacts/exports/missing/stream').subscribe({
        error: (err: Error) => resolve(err)
      });
    });

    expect(error.message).toContain('404');
    expect(notificationErrorSpy).toHaveBeenCalledWith(error.message);
  });

  it('triggerDownload creates, clicks, and removes an anchor element', () => {
    const clickSpy = vi.fn();
    const removeSpy = vi.fn();
    const fakeAnchor = {
      href: '',
      download: '',
      rel: '',
      style: { display: '' },
      click: clickSpy,
      remove: removeSpy
    } as unknown as HTMLAnchorElement;

    const createElementSpy = vi
      .spyOn(document, 'createElement')
      .mockReturnValue(fakeAnchor);
    const appendSpy = vi
      .spyOn(document.body, 'appendChild')
      .mockReturnValue(fakeAnchor);

    service.triggerDownload(
      createSnapshot({
        status: 'Completed',
        fileName: 'contacts-2026.csv',
        downloadUrl: '/api/contacts/exports/job-123/download?tenantId=t1&expires=999&sig=abc'
      })
    );

    expect(createElementSpy).toHaveBeenCalledWith('a');
    expect(fakeAnchor.href).toBe(
      `${environment.apiUrl}/contacts/exports/job-123/download?tenantId=t1&expires=999&sig=abc`
    );
    expect(fakeAnchor.download).toBe('contacts-2026.csv');
    expect(appendSpy).toHaveBeenCalledWith(fakeAnchor);
    expect(clickSpy).toHaveBeenCalledTimes(1);
    expect(removeSpy).toHaveBeenCalledTimes(1);
  });

  it('triggerDownload does nothing when downloadUrl is null', () => {
    const createElementSpy = vi.spyOn(document, 'createElement');

    service.triggerDownload(createSnapshot({ downloadUrl: null }));

    expect(createElementSpy).not.toHaveBeenCalled();
  });
});
