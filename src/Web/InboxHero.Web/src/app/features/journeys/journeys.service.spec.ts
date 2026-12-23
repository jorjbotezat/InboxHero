import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { of } from 'rxjs';
import { JourneysService } from './journeys.service';
import { SseClientService } from '../../shared/services/sse-client.service';

describe('JourneysService', () => {
  let service: JourneysService;
  let httpMock: HttpTestingController;
  let sseMock: { stream: ReturnType<typeof vi.fn> };

  beforeEach(() => {
    sseMock = { stream: vi.fn().mockReturnValue(of({ journeyId: 'j1', nodes: [] })) };

    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: SseClientService, useValue: sseMock }
      ]
    });

    service = TestBed.inject(JourneysService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('lists journeys with optional status query param', () => {
    service.listJourneys(2, 15, 'Active').subscribe();

    const req = httpMock.expectOne('/journeys?page=2&pageSize=15&status=Active');
    expect(req.request.method).toBe('GET');
    req.flush({ items: [], page: 2, pageSize: 15, totalCount: 0, totalPages: 0 });
  });

  it('fetches temporal history and publishes journey', () => {
    service.getHistory('j-1').subscribe();
    const historyReq = httpMock.expectOne('/journeys/j-1/history');
    expect(historyReq.request.method).toBe('GET');
    historyReq.flush([]);

    service.publishJourney('j-1').subscribe();
    const publishReq = httpMock.expectOne('/journeys/j-1/publish');
    expect(publishReq.request.method).toBe('POST');
    publishReq.flush({ id: 'j-1', status: 'Active' });
  });

  it('delegates metrics streaming to SseClientService', () => {
    service.streamMetrics('j-1').subscribe();
    expect(sseMock.stream).toHaveBeenCalledWith('/journeys/j-1/metrics/stream');
  });
});
