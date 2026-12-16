import { DOCUMENT } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Observable, tap } from 'rxjs';
import { RuntimeConfigService } from '../../core/config/runtime-config.service';
import { NotificationService } from '../services/notification.service';
import { SseClientService } from '../services/sse-client.service';
import {
  ExportJobSnapshot,
  ExportProgressDialogData,
  StartExportOptions,
  StartExportResponse,
  isTerminalExportStatus
} from './export-job.model';
import { ExportProgressDialogComponent } from './export-progress-dialog.component';

const MAX_TRANSIENT_RETRIES = 3;
const RETRY_DELAY_MS = 1500;

@Injectable({ providedIn: 'root' })
export class ExportRunnerService {
  private readonly http = inject(HttpClient);
  private readonly dialog = inject(MatDialog);
  private readonly notifications = inject(NotificationService);
  private readonly runtimeConfig = inject(RuntimeConfigService);
  private readonly sseClient = inject(SseClientService);
  private readonly document = inject(DOCUMENT);

  startExport(options: StartExportOptions): void {
    const relativeStartUrl = this.toRelativeApiPath(options.startUrl);

    this.http.post<StartExportResponse>(relativeStartUrl, {}).subscribe({
      next: response => {
        if (!response?.jobId) {
          this.notifications.error('Failed to start export: missing job ID.');
          return;
        }

        const streamUrl = options.streamUrlForJob(response.jobId);
        const stream$ = this.streamExportProgress(streamUrl);
        const dialogData: ExportProgressDialogData = {
          title: options.title,
          stream$,
          onDownload: snapshot => this.triggerDownload(snapshot)
        };

        this.dialog.open(ExportProgressDialogComponent, {
          width: '480px',
          maxWidth: '95vw',
          data: dialogData
        });
      },
      error: () => {
        // HTTP errors are reported globally by errorInterceptor.
      }
    });
  }

  streamExportProgress(streamUrl: string): Observable<ExportJobSnapshot> {
    const fullUrl = this.resolveApiUrl(streamUrl);

    return this.sseClient
      .stream<ExportJobSnapshot>(fullUrl, {
        maxRetries: MAX_TRANSIENT_RETRIES,
        retryDelayMs: RETRY_DELAY_MS,
        completeOn404: false,
        flushRemainingBufferOnDone: true,
        isTerminal: snapshot => isTerminalExportStatus(snapshot.status),
        onTerminal: snapshot => this.notifyTerminalErrorIfNeeded(snapshot)
      })
      .pipe(
        tap({
          error: (err: unknown) => {
            const message =
              err instanceof Error ? err.message : 'Export progress stream failed unexpectedly.';
            this.notifications.error(message);
          }
        })
      );
  }

  triggerDownload(snapshot: ExportJobSnapshot): void {
    if (!snapshot.downloadUrl) {
      return;
    }

    const resolvedUrl = this.resolveApiUrl(snapshot.downloadUrl);
    const link = this.document.createElement('a');
    link.href = resolvedUrl;
    link.download = snapshot.fileName ?? '';
    link.rel = 'noopener';
    link.style.display = 'none';

    this.document.body.appendChild(link);
    link.click();
    link.remove();
  }

  toRelativeApiPath(url: string): string {
    if (url.startsWith('http://') || url.startsWith('https://')) {
      return url;
    }
    if (url.startsWith('/api/')) {
      return url.slice(4);
    }
    return url.startsWith('/') ? url : `/${url}`;
  }

  resolveApiUrl(url: string): string {
    if (url.startsWith('http://') || url.startsWith('https://')) {
      return url;
    }
    return `${this.runtimeConfig.apiUrl}${this.toRelativeApiPath(url)}`;
  }

  private notifyTerminalErrorIfNeeded(snapshot: ExportJobSnapshot): void {
    if (snapshot.status === 'Failed') {
      this.notifications.error(snapshot.errorMessage || 'Export failed.');
    } else if (snapshot.status === 'Expired') {
      this.notifications.error('Export expired before it could be downloaded.');
    }
  }
}
