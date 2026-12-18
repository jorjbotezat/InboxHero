import { Injectable, inject } from '@angular/core';
import { Observable, Subscriber } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { RuntimeConfigService } from '../../core/config/runtime-config.service';

export interface SseStreamOptions<T> {
  maxRetries?: number;
  retryDelayMs?: number;
  completeOn404?: boolean;
  isTerminal?: (event: T) => boolean;
  onTerminal?: (event: T) => void;
  flushRemainingBufferOnDone?: boolean;
}

const DEFAULT_RETRY_DELAY_MS = 2000;

@Injectable({ providedIn: 'root' })
export class SseClientService {
  private readonly authService = inject(AuthService);
  private readonly runtimeConfig = inject(RuntimeConfigService);

  stream<T>(relativeOrFullUrl: string, options: SseStreamOptions<T> = {}): Observable<T> {
    return new Observable<T>(subscriber => {
      const controller = new AbortController();
      const fullUrl = this.resolveUrl(relativeOrFullUrl);

      void this.runLoop(fullUrl, options, controller, subscriber);

      return () => controller.abort();
    });
  }

  private resolveUrl(relativeOrFullUrl: string): string {
    if (relativeOrFullUrl.startsWith('http://') || relativeOrFullUrl.startsWith('https://')) {
      return relativeOrFullUrl;
    }

    const normalizedPath = relativeOrFullUrl.startsWith('/')
      ? relativeOrFullUrl
      : `/${relativeOrFullUrl}`;
    return `${this.runtimeConfig.apiUrl}${normalizedPath}`;
  }

  private buildHeaders(): Record<string, string> {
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

  private async runLoop<T>(
    fullUrl: string,
    options: SseStreamOptions<T>,
    controller: AbortController,
    subscriber: Subscriber<T>
  ): Promise<void> {
    const retryDelayMs = options.retryDelayMs ?? DEFAULT_RETRY_DELAY_MS;
    const maxRetries = options.maxRetries;
    let attempts = 0;

    while (!controller.signal.aborted && !subscriber.closed) {
      try {
        const done = await this.consumeResponse(fullUrl, options, controller, subscriber);
        if (done) {
          return;
        }
        attempts = 0;
      } catch (err: unknown) {
        if (this.isAbortError(err, controller, subscriber)) {
          return;
        }

        attempts++;
        const isNonRetryable = err instanceof NonRetryableSseError;
        const exceededRetries =
          maxRetries !== undefined && Number.isFinite(maxRetries) && attempts >= maxRetries;

        if (isNonRetryable || exceededRetries) {
          subscriber.error(
            err instanceof Error ? err : new Error('SSE stream failed unexpectedly.')
          );
          return;
        }

        await new Promise(resolve => setTimeout(resolve, retryDelayMs));
      }
    }
  }

  private async consumeResponse<T>(
    fullUrl: string,
    options: SseStreamOptions<T>,
    controller: AbortController,
    subscriber: Subscriber<T>
  ): Promise<boolean> {
    const response = await fetch(fullUrl, {
      method: 'GET',
      headers: this.buildHeaders(),
      signal: controller.signal
    });

    if (!response.ok || !response.body) {
      if (response.status === 404 && options.completeOn404) {
        subscriber.complete();
        return true;
      }

      const errorMessage = `SSE stream failed: ${response.status} ${response.statusText}`.trim();
      if (response.status >= 400 && response.status < 500) {
        throw new NonRetryableSseError(errorMessage);
      }
      throw new Error(errorMessage);
    }

    return this.readStream(response.body, options, controller, subscriber);
  }

  private async readStream<T>(
    body: ReadableStream<Uint8Array>,
    options: SseStreamOptions<T>,
    controller: AbortController,
    subscriber: Subscriber<T>
  ): Promise<boolean> {
    const reader = body.getReader();
    const decoder = new TextDecoder('utf-8');
    let buffer = '';

    while (!subscriber.closed && !controller.signal.aborted) {
      const { done, value } = await reader.read();
      if (done) {
        if (options.flushRemainingBufferOnDone && buffer.trim()) {
          this.processLines([buffer], options, controller, subscriber);
        }
        return subscriber.closed || controller.signal.aborted;
      }

      buffer += decoder.decode(value, { stream: true });
      const lines = buffer.split('\n');
      buffer = lines.pop() ?? '';

      if (this.processLines(lines, options, controller, subscriber)) {
        return true;
      }
    }

    return controller.signal.aborted || subscriber.closed;
  }

  private processLines<T>(
    lines: string[],
    options: SseStreamOptions<T>,
    controller: AbortController,
    subscriber: Subscriber<T>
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
        const data = JSON.parse(jsonStr) as T;
        subscriber.next(data);

        if (options.isTerminal?.(data)) {
          options.onTerminal?.(data);
          controller.abort();
          subscriber.complete();
          return true;
        }
      } catch {
        // Ignore non-JSON keep-alive payloads
      }
    }

    return false;
  }

  private isAbortError<T>(
    err: unknown,
    controller: AbortController,
    subscriber: Subscriber<T>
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
