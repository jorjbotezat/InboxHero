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
import { SseClientService } from '../../shared/services/sse-client.service';

@Injectable({
  providedIn: 'root'
})
export class ContactsService {
  private readonly http = inject(HttpClient);
  private readonly sseClient = inject(SseClientService);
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
    return this.sseClient.stream<CsvImportProgressResponse>(
      `${this.baseUrl}/import/${jobId}/stream`,
      {
        completeOn404: true,
        retryDelayMs: 1500,
        isTerminal: data => data.status === 'Completed' || data.status === 'Failed'
      }
    );
  }
}
