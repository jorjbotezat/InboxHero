import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { Segment, CreateSegmentRequest, UpdateSegmentRequest } from './models/segment.model';
import { PaginatedResult } from '../../core/models/paginated-result.model';

export interface SegmentContact {
  id: string;
  email: string;
  firstName?: string;
  lastName?: string;
  phoneNumber?: string;
  company?: string;
  jobTitle?: string;
}

@Injectable({
  providedIn: 'root'
})
export class SegmentsService {
  private http = inject(HttpClient);
  private readonly baseUrl = '/segments';

  getSegments(page = 1, pageSize = 10): Observable<PaginatedResult<Segment>> {
    const params = new HttpParams()
      .set('page', page.toString())
      .set('pageSize', pageSize.toString());

    return this.http.get<PaginatedResult<Segment>>(this.baseUrl, { params });
  }

  getSegment(id: string): Observable<Segment> {
    return this.http.get<Segment>(`${this.baseUrl}/${id}`);
  }

  createSegment(request: CreateSegmentRequest): Observable<Segment> {
    return this.http.post<Segment>(this.baseUrl, request);
  }

  updateSegment(id: string, request: UpdateSegmentRequest): Observable<Segment> {
    return this.http.put<Segment>(`${this.baseUrl}/${id}`, request);
  }

  deleteSegment(id: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }

  getSegmentContacts(segmentId: string, page = 1, pageSize = 10): Observable<PaginatedResult<SegmentContact>> {
    const params = new HttpParams().set('page', page.toString()).set('pageSize', pageSize.toString());
    return this.http.get<PaginatedResult<SegmentContact>>(`${this.baseUrl}/${segmentId}/contacts`, { params });
  }
}
