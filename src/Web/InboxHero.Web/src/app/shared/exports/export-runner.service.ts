import { DOCUMENT } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Observable, Subscriber } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthService } from '../../core/auth/auth.service';
import { NotificationService } from '../services/notification.service';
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
  private readonly authService = inject(AuthService);
  private readonly notifications = inject(NotificationService);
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
    return new Observable<ExportJobSnapshot>(subscriber => {
      const controller = new AbortController();
      const headers = this.buildSseHeaders();
      const fullUrl = this.resolveApiUrl(streamUrl);

      void this.runSseLoop(fullUrl, headers, controller, subscriber);

      return () => controller.abort();
    });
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
    return `${environment.apiUrl}${this.toRelativeApiPath(url)}`;
  }

  private buildSseHeaders(): Record<string, string> {
    const headers: Record<string, string> = { Accept: 'text/event-stream' };
    const token = this.authService.getAccessToken();
    if (token) {
      headers['Authorization'] = `Bearer ${token}`;
    }

    const tenantId = this.authService.currentTenantId();
    if (tenantId) {
      headers['X-Tenant-Id'] = tenantId;
    }

    return headers;
  }

  private async runSseLoop(
    fullUrl: string,
    headers: Record<string, string>,
    controller: AbortController,
    subscriber: Subscriber<ExportJobSnapshot>
  ): Promise<void> {
    let attempts = 0;

    while (!controller.signal.aborted && !subscriber.closed) {
      try {
        const done = await this.consumeSseResponse(fullUrl, headers, controller, subscriber);
        if (done) {
          return;
        }
        attempts = 0;
      } catch (err: unknown) {
        if (this.isAbortError(err, controller, subscriber)) {
          return;
        }

        const isNonRetryable = err instanceof NonRetryableSseError;
        attempts++;
        if (isNonRetryable || attempts >= MAX_TRANSIENT_RETRIES) {
          const message =
            err instanceof Error ? err.message : 'Export progress stream failed unexpectedly.';
          this.notifications.error(message);
          subscriber.error(err instanceof Error ? err : new Error(message));
          return;
        }

        await new Promise(resolve => setTimeout(resolve, RETRY_DELAY_MS));
      }
    }
  }

  private async consumeSseResponse(
    fullUrl: string,
    headers: Record<string, string>,
    controller: AbortController,
    subscriber: Subscriber<ExportJobSnapshot>
  ): Promise<boolean> {
    const response = await fetch(fullUrl, { method: 'GET', headers, signal: controller.signal });
    if (!response.ok || !response.body) {
      const errorMessage = `Export stream failed: ${response.status} ${response.statusText}`.trim();
      if (response.status >= 400 && response.status < 500) {
        throw new NonRetryableSseError(errorMessage);
      }
      throw new Error(errorMessage);
    }

    const reader = response.body.getReader();
    const decoder = new TextDecoder('utf-8');
    let buffer = '';

    while (!subscriber.closed && !controller.signal.aborted) {
      const { done, value } = await reader.read();
      if (done) {
        if (buffer.trim()) {
          this.processSseLines([buffer], controller, subscriber);
        }
        return subscriber.closed || controller.signal.aborted;
      }

      buffer += decoder.decode(value, { stream: true });
      const lines = buffer.split('\n');
      buffer = lines.pop() ?? '';

      if (this.processSseLines(lines, controller, subscriber)) {
        return true;
      }
    }

    return controller.signal.aborted || subscriber.closed;
  }

  private processSseLines(
    lines: string[],
    controller: AbortController,
    subscriber: Subscriber<ExportJobSnapshot>
  ): boolean {
    for (const line of lines) {
      const trimmed = line.trim();
      if (!trimmed.startsWith('data:')) {
        continue;
      }

      const jsonStr = trimmed.substring(5).trim();
      if (!jsonStr) {
        continue;
      }

      try {
        const snapshot = JSON.parse(jsonStr) as ExportJobSnapshot;
        subscriber.next(snapshot);

        if (isTerminalExportStatus(snapshot.status)) {
          this.notifyTerminalErrorIfNeeded(snapshot);
          controller.abort();
          subscriber.complete();
          return true;
        }
      } catch {
        // Ignore non-JSON keep-alive chunks
      }
    }

    return false;
  }

  private notifyTerminalErrorIfNeeded(snapshot: ExportJobSnapshot): void {
    if (snapshot.status === 'Failed') {
      this.notifications.error(snapshot.errorMessage || 'Export failed.');
    } else if (snapshot.status === 'Expired') {
      this.notifications.error('Export expired before it could be downloaded.');
    }
  }

  private isAbortError(
    err: unknown,
    controller: AbortController,
    subscriber: Subscriber<ExportJobSnapshot>
  ): boolean {
    const errorName = err instanceof Error ? err.name : '';
    return errorName === 'AbortError' || controller.signal.aborted || subscriber.closed;
  }
}

class NonRetryableSseError extends Error {
  constructor(message: string) {
    super(message);
    this.name = 'NonRetryableSseError';
  }
}
