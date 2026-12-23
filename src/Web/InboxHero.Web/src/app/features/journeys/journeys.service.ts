import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { PaginatedResult } from '../../core/models/paginated-result.model';
import { SseClientService } from '../../shared/services/sse-client.service';
import {
  CreateJourneyRequest,
  JourneyEnrollmentItem,
  JourneyEnrollmentStatus,
  JourneyHistoryItem,
  JourneyListItem,
  JourneyMetricsSnapshot,
  JourneyResponse,
  JourneyStatus,
  UpdateJourneyDraftRequest
} from './models/journey.model';

@Injectable({
  providedIn: 'root'
})
export class JourneysService {
  private readonly http = inject(HttpClient);
  private readonly sse = inject(SseClientService);
  private readonly baseUrl = '/journeys';

  listJourneys(page = 1, pageSize = 10, status?: JourneyStatus): Observable<PaginatedResult<JourneyListItem>> {
    let params = new HttpParams()
      .set('page', page.toString())
      .set('pageSize', pageSize.toString());

    if (status) {
      params = params.set('status', status);
    }

    return this.http.get<PaginatedResult<JourneyListItem>>(this.baseUrl, { params });
  }

  getJourney(id: string): Observable<JourneyResponse> {
    return this.http.get<JourneyResponse>(`${this.baseUrl}/${id}`);
  }

  createJourney(request: CreateJourneyRequest): Observable<JourneyResponse> {
    return this.http.post<JourneyResponse>(this.baseUrl, request);
  }

  updateJourneyDraft(id: string, request: UpdateJourneyDraftRequest): Observable<JourneyResponse> {
    return this.http.put<JourneyResponse>(`${this.baseUrl}/${id}`, request);
  }

  publishJourney(id: string): Observable<JourneyResponse> {
    return this.http.post<JourneyResponse>(`${this.baseUrl}/${id}/publish`, {});
  }

  pauseJourney(id: string): Observable<JourneyResponse> {
    return this.http.post<JourneyResponse>(`${this.baseUrl}/${id}/pause`, {});
  }

  resumeJourney(id: string): Observable<JourneyResponse> {
    return this.http.post<JourneyResponse>(`${this.baseUrl}/${id}/resume`, {});
  }

  stopJourney(id: string): Observable<JourneyResponse> {
    return this.http.post<JourneyResponse>(`${this.baseUrl}/${id}/stop`, {});
  }

  getHistory(id: string): Observable<JourneyHistoryItem[]> {
    return this.http.get<JourneyHistoryItem[]>(`${this.baseUrl}/${id}/history`);
  }

  listEnrollments(
    id: string,
    page = 1,
    pageSize = 20,
    status?: JourneyEnrollmentStatus,
    nodeId?: string
  ): Observable<PaginatedResult<JourneyEnrollmentItem>> {
    let params = new HttpParams()
      .set('page', page.toString())
      .set('pageSize', pageSize.toString());

    if (status) {
      params = params.set('status', status);
    }

    if (nodeId) {
      params = params.set('nodeId', nodeId);
    }

    return this.http.get<PaginatedResult<JourneyEnrollmentItem>>(`${this.baseUrl}/${id}/enrollments`, { params });
  }

  exitEnrollment(journeyId: string, enrollmentId: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${journeyId}/enrollments/${enrollmentId}/exit`, {});
  }

  getMetrics(id: string): Observable<JourneyMetricsSnapshot> {
    return this.http.get<JourneyMetricsSnapshot>(`${this.baseUrl}/${id}/metrics`);
  }

  streamMetrics(id: string): Observable<JourneyMetricsSnapshot> {
    return this.sse.stream<JourneyMetricsSnapshot>(`${this.baseUrl}/${id}/metrics/stream`);
  }
}
