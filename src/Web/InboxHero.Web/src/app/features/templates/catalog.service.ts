import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import {
  CatalogTemplate,
  CatalogTemplateContent,
  CreateCatalogTemplateRequest,
  UpdateCatalogTemplateRequest
} from './models/template.model';
import { PaginatedResult } from '../../core/models/paginated-result.model';

@Injectable({
  providedIn: 'root'
})
export class CatalogService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/catalog/templates';

  getCatalogTemplates(page = 1, pageSize = 12, category?: string): Observable<PaginatedResult<CatalogTemplate>> {
    let params = new HttpParams()
      .set('page', page.toString())
      .set('pageSize', pageSize.toString());

    if (category && category !== 'All') {
      params = params.set('category', category);
    }

    return this.http.get<PaginatedResult<CatalogTemplate>>(this.baseUrl, { params });
  }

  getCatalogTemplate(id: string): Observable<CatalogTemplate> {
    return this.http.get<CatalogTemplate>(`${this.baseUrl}/${id}`);
  }

  getCatalogTemplateContent(id: string): Observable<CatalogTemplateContent> {
    return this.http.get<CatalogTemplateContent>(`${this.baseUrl}/${id}/content`);
  }

  createCatalogTemplate(request: CreateCatalogTemplateRequest): Observable<CatalogTemplate> {
    return this.http.post<CatalogTemplate>(this.baseUrl, request);
  }

  updateCatalogTemplate(id: string, request: UpdateCatalogTemplateRequest): Observable<CatalogTemplate> {
    return this.http.patch<CatalogTemplate>(`${this.baseUrl}/${id}`, request);
  }

  updateCatalogTemplateContent(id: string, html: string, designJson?: string): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/${id}/content`, { html, designJson });
  }

  deleteCatalogTemplate(id: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }
}
