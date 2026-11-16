import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import {
  AnalyzeCsvImportResponse,
  Contact,
  ContactSchema,
  CreateContactRequest,
  CsvImportConflictsResponse,
  CsvImportJobResponse,
  CsvImportProgressResponse,
  ResolveCsvImportConflictsRequest,
  StageCsvImportRequest,
  UpdateContactRequest,
  UpsertContactSchemaRequest
} from './models/contact.model';
import { PaginatedResult } from '../../core/models/paginated-result.model';
import { AuthService } from '../../core/auth/auth.service';
import { environment } from '../../../environments/environment';

@Injectable({
  providedIn: 'root'
})
export class ContactsService {
  private http = inject(HttpClient);
  private authService = inject(AuthService);
  private readonly baseUrl = '/contacts';

  getContacts(page = 1, pageSize = 10): Observable<PaginatedResult<Contact>> {
    const params = new HttpParams()
      .set('page', page.toString())
      .set('pageSize', pageSize.toString());

    return this.http.get<PaginatedResult<Contact>>(this.baseUrl, { params });
  }

  getContact(id: string): Observable<Contact> {
    return this.http.get<Contact>(`${this.baseUrl}/${id}`);
  }

  createContact(request: CreateContactRequest): Observable<Contact> {
    return this.http.post<Contact>(this.baseUrl, request);
  }

  updateContact(id: string, request: UpdateContactRequest): Observable<Contact> {
    return this.http.put<Contact>(`${this.baseUrl}/${id}`, request);
  }

  deleteContact(id: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }

  getSchema(): Observable<ContactSchema> {
    return this.http.get<ContactSchema>(`${this.baseUrl}/schema`);
  }

  updateSchema(request: UpsertContactSchemaRequest): Observable<ContactSchema> {
    return this.http.put<ContactSchema>(`${this.baseUrl}/schema`, request);
  }

  analyzeCsvImport(file: File): Observable<AnalyzeCsvImportResponse> {
    const formData = new FormData();
    formData.append('file', file, file.name);
    return this.http.post<AnalyzeCsvImportResponse>(`${this.baseUrl}/import/analyze`, formData);
  }

  stageCsvImport(file: File, request: StageCsvImportRequest): Observable<CsvImportJobResponse> {
    const formData = new FormData();
    formData.append('file', file, file.name);
    formData.append('payload', JSON.stringify(request));
    return this.http.post<CsvImportJobResponse>(`${this.baseUrl}/import/stage`, formData);
  }

  getCsvImportJob(jobId: string): Observable<CsvImportJobResponse> {
    return this.http.get<CsvImportJobResponse>(`${this.baseUrl}/import/${jobId}`);
  }

  getCsvImportConflicts(jobId: string, page = 1, pageSize = 50): Observable<CsvImportConflictsResponse> {
    const params = new HttpParams()
      .set('page', page.toString())
      .set('pageSize', pageSize.toString());
    return this.http.get<CsvImportConflictsResponse>(`${this.baseUrl}/import/${jobId}/conflicts`, { params });
  }

  resolveCsvImportConflicts(jobId: string, request: ResolveCsvImportConflictsRequest): Observable<CsvImportJobResponse> {
    return this.http.post<CsvImportJobResponse>(`${this.baseUrl}/import/${jobId}/resolve-conflicts`, request);
  }

  streamCsvImportProgress(jobId: string): Observable<CsvImportProgressResponse> {
    return new Observable<CsvImportProgressResponse>(subscriber => {
      const controller = new AbortController();
      const headers = this.buildSseHeaders();
      const fullUrl = `${environment.apiUrl}${this.baseUrl}/import/${jobId}/stream`;

      void this.runSseLoop(fullUrl, headers, controller, subscriber);

      return () => controller.abort();
    });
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
    subscriber: import('rxjs').Subscriber<CsvImportProgressResponse>
  ): Promise<void> {
    while (!controller.signal.aborted && !subscriber.closed) {
      try {
        const done = await this.consumeSseResponse(fullUrl, headers, controller, subscriber);
        if (done) {
          return;
        }
      } catch (err: unknown) {
        const errorName = err instanceof Error ? err.name : '';
        if (errorName === 'AbortError' || controller.signal.aborted || subscriber.closed) {
          return;
        }
        await new Promise(resolve => setTimeout(resolve, 1500));
      }
    }
  }

  private async consumeSseResponse(
    fullUrl: string,
    headers: Record<string, string>,
    controller: AbortController,
    subscriber: import('rxjs').Subscriber<CsvImportProgressResponse>
  ): Promise<boolean> {
    const response = await fetch(fullUrl, { method: 'GET', headers, signal: controller.signal });
    if (!response.ok || !response.body) {
      if (response.status === 404) {
        subscriber.complete();
        return true;
      }
      throw new Error(`SSE stream failed: ${response.status} ${response.statusText}`);
    }

    const reader = response.body.getReader();
    const decoder = new TextDecoder('utf-8');
    let buffer = '';

    while (!subscriber.closed && !controller.signal.aborted) {
      const { done, value } = await reader.read();
      if (done) {
        return false;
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
    subscriber: import('rxjs').Subscriber<CsvImportProgressResponse>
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
        const data = JSON.parse(jsonStr) as CsvImportProgressResponse;
        subscriber.next(data);

        if (data.status === 'Completed' || data.status === 'Failed') {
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
}
