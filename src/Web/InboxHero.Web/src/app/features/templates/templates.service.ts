import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { EmailTemplate, CreateTemplateRequest, UpdateTemplateRequest } from './models/template.model';
import { PaginatedResult } from '../../core/models/paginated-result.model';

@Injectable({
  providedIn: 'root'
})
export class TemplatesService {
  private http = inject(HttpClient);
  private readonly baseUrl = '/templates';

  getTemplates(page = 1, pageSize = 50): Observable<PaginatedResult<EmailTemplate>> {
    const params = new HttpParams()
      .set('page', page.toString())
      .set('pageSize', pageSize.toString());

    return this.http.get<PaginatedResult<EmailTemplate>>(this.baseUrl, { params });
  }

  getTemplate(id: string): Observable<EmailTemplate> {
    return this.http.get<EmailTemplate>(`${this.baseUrl}/${id}`);
  }

  createTemplate(request: CreateTemplateRequest): Observable<EmailTemplate> {
    return this.http.post<EmailTemplate>(this.baseUrl, request);
  }

  updateTemplate(id: string, request: UpdateTemplateRequest): Observable<EmailTemplate> {
    return this.http.patch<EmailTemplate>(`${this.baseUrl}/${id}`, request);
  }

  deleteTemplate(id: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }

  publishTemplate(id: string): Observable<EmailTemplate> {
    return this.http.post<EmailTemplate>(`${this.baseUrl}/${id}/publish`, {});
  }

  unpublishTemplate(id: string): Observable<EmailTemplate> {
    return this.http.post<EmailTemplate>(`${this.baseUrl}/${id}/unpublish`, {});
  }

  getTemplateContent(id: string): Observable<{ htmlContent: string }> {
    return this.http.get<{ htmlContent: string }>(`${this.baseUrl}/${id}/content`);
  }

  updateTemplateContent(id: string, htmlContent: string): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/${id}/content`, { htmlContent });
  }
}

