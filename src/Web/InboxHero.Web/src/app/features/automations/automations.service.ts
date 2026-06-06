import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import {
  AutomationJourney,
  CreateAutomationJourneyRequest,
  UpdateAutomationJourneyRequest
} from './models/automation.model';
import { PaginatedResult } from '../../core/models/paginated-result.model';

@Injectable({
  providedIn: 'root'
})
export class AutomationsService {
  private http = inject(HttpClient);
  private readonly baseUrl = '/journeys';

  getJourneys(page = 1, pageSize = 10): Observable<PaginatedResult<AutomationJourney>> {
    const params = new HttpParams()
      .set('page', page.toString())
      .set('pageSize', pageSize.toString());

    return this.http.get<PaginatedResult<AutomationJourney>>(this.baseUrl, { params });
  }

  getJourney(id: string): Observable<AutomationJourney> {
    return this.http.get<AutomationJourney>(`${this.baseUrl}/${id}`);
  }

  createJourney(request: CreateAutomationJourneyRequest): Observable<AutomationJourney> {
    return this.http.post<AutomationJourney>(this.baseUrl, request);
  }

  updateJourney(id: string, request: UpdateAutomationJourneyRequest): Observable<AutomationJourney> {
    return this.http.put<AutomationJourney>(`${this.baseUrl}/${id}`, request);
  }

  activateJourney(id: string): Observable<AutomationJourney> {
    return this.http.post<AutomationJourney>(`${this.baseUrl}/${id}/activate`, {});
  }

  pauseJourney(id: string): Observable<AutomationJourney> {
    return this.http.post<AutomationJourney>(`${this.baseUrl}/${id}/pause`, {});
  }
}
