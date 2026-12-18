import { TestBed } from '@angular/core/testing';
import { AuthService } from '../../core/auth/auth.service';
import { RuntimeConfigService } from '../../core/config/runtime-config.service';
import { SseClientService } from './sse-client.service';

interface TestEvent {
  id: number;
  done?: boolean;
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

describe('SseClientService', () => {
  let service: SseClientService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        SseClientService,
        {
          provide: AuthService,
          useValue: {
            getAccessToken: () => 'bearer-token-123',
            currentTenantId: () => 'tenant-99'
          }
        },
        {
          provide: RuntimeConfigService,
          useValue: {
            apiUrl: 'https://api.example.com/api',
            keycloakUrl: 'https://auth.example.com'
          }
        }
      ]
    });

    service = TestBed.inject(SseClientService);
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('resolves relative URL against RuntimeConfigService, sends auth headers, ignores keep-alives, and completes on terminal event', async () => {
    const onTerminal = vi.fn();
    const fetchSpy = vi
      .spyOn(globalThis, 'fetch')
      .mockResolvedValue(
        createSseResponse([
          `: keep-alive\n\ndata: {"id":1}\n\n`,
          `data: invalid-json\n\ndata: {"id":2,"done":true}\n\n`
        ])
      );

    const events: TestEvent[] = [];
    await new Promise<void>((resolve, reject) => {
      service
        .stream<TestEvent>('/analytics/campaigns/1/stream', {
          isTerminal: event => Boolean(event.done),
          onTerminal
        })
        .subscribe({
          next: event => events.push(event),
          error: err => reject(err),
          complete: () => resolve()
        });
    });

    expect(fetchSpy).toHaveBeenCalledTimes(1);
    const [calledUrl, init] = fetchSpy.mock.calls[0];
    expect(calledUrl).toBe('https://api.example.com/api/analytics/campaigns/1/stream');
    expect(init?.headers).toEqual({
      Accept: 'text/event-stream',
      Authorization: 'Bearer bearer-token-123',
      'X-Tenant-Id': 'tenant-99'
    });
    expect(events).toEqual([{ id: 1 }, { id: 2, done: true }]);
    expect(onTerminal).toHaveBeenCalledWith({ id: 2, done: true });
  });

  it('completes on HTTP 404 when completeOn404 is true', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(null, { status: 404, statusText: 'Not Found' })
    );

    const completed = await new Promise<boolean>((resolve, reject) => {
      service
        .stream<TestEvent>('/contacts/import/job-1/stream', { completeOn404: true })
        .subscribe({
          error: err => reject(err),
          complete: () => resolve(true)
        });
    });

    expect(completed).toBe(true);
  });

  it('errors immediately on HTTP 404 when completeOn404 is false', async () => {
    const fetchSpy = vi
      .spyOn(globalThis, 'fetch')
      .mockResolvedValue(new Response(null, { status: 404, statusText: 'Not Found' }));

    const error = await new Promise<Error>(resolve => {
      service
        .stream<TestEvent>('https://api.example.com/api/exports/missing/stream', {
          maxRetries: 3,
          retryDelayMs: 1
        })
        .subscribe({
          error: (err: Error) => resolve(err)
        });
    });

    expect(fetchSpy).toHaveBeenCalledTimes(1);
    expect(error.message).toContain('404');
  });

  it('retries transient 5xx failures up to maxRetries and then errors', async () => {
    const fetchSpy = vi
      .spyOn(globalThis, 'fetch')
      .mockResolvedValue(new Response(null, { status: 503, statusText: 'Service Unavailable' }));

    const error = await new Promise<Error>(resolve => {
      service
        .stream<TestEvent>('/exports/job-1/stream', {
          maxRetries: 2,
          retryDelayMs: 1
        })
        .subscribe({
          error: (err: Error) => resolve(err)
        });
    });

    expect(fetchSpy).toHaveBeenCalledTimes(2);
    expect(error.message).toContain('503');
  });

  it('flushes trailing buffered line without trailing newline when flushRemainingBufferOnDone is true', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      createSseResponse(['data: {"id":42,"done":true}'])
    );

    const events: TestEvent[] = [];
    await new Promise<void>((resolve, reject) => {
      service
        .stream<TestEvent>('/exports/job-2/stream', {
          flushRemainingBufferOnDone: true,
          isTerminal: event => Boolean(event.done)
        })
        .subscribe({
          next: event => events.push(event),
          error: err => reject(err),
          complete: () => resolve()
        });
    });

    expect(events).toEqual([{ id: 42, done: true }]);
  });
});
