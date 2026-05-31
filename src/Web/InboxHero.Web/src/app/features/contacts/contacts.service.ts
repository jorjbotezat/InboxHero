import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { Contact, ContactSchema, CreateContactRequest, UpdateContactRequest, UpsertContactSchemaRequest, ImportJobResponse, UploadImportFileResponse, StartImportRequest } from './models/contact.model';
import { PaginatedResult } from '../../core/models/paginated-result.model';

@Injectable({
  providedIn: 'root'
})
export class ContactsService {
  private http = inject(HttpClient);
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

  getSchema(): Observable<ContactSchema | null> {
    return this.http.get<ContactSchema>(`${this.baseUrl}/schema`).pipe(
      catchError(() => of(null))
    );
  }

  createSchema(request: UpsertContactSchemaRequest): Observable<ContactSchema> {
    return this.http.post<ContactSchema>(`${this.baseUrl}/schema`, request);
  }

  updateSchema(request: UpsertContactSchemaRequest): Observable<ContactSchema> {
    return this.http.put<ContactSchema>(`${this.baseUrl}/schema`, request);
  }

  uploadImportFile(file: File): Observable<UploadImportFileResponse> {
    const formData = new FormData();
    formData.append('file', file);
    return this.http.post<UploadImportFileResponse>(`${this.baseUrl}/import/upload`, formData);
  }

  startImport(request: StartImportRequest): Observable<ImportJobResponse> {
    return this.http.post<ImportJobResponse>(`${this.baseUrl}/import/start`, request);
  }

  getImportStatus(jobId: string): Observable<ImportJobResponse> {
    return this.http.get<ImportJobResponse>(`${this.baseUrl}/import/${jobId}`);
  }

  getImportErrors(jobId: string): Observable<Blob> {
    return this.http.get(`${this.baseUrl}/import/${jobId}/errors`, { responseType: 'blob' });
  }
}
