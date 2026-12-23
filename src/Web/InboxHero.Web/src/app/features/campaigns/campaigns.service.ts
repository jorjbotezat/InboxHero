import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { Campaign, CampaignKind, CreateCampaignRequest, ScheduleCampaignRequest } from './models/campaign.model';
import { PaginatedResult } from '../../core/models/paginated-result.model';

@Injectable({
  providedIn: 'root'
})
export class CampaignsService {
  private http = inject(HttpClient);
  private readonly baseUrl = '/campaigns';

  getCampaigns(page = 1, pageSize = 10, kind?: CampaignKind): Observable<PaginatedResult<Campaign>> {
    let params = new HttpParams()
      .set('page', page.toString())
      .set('pageSize', pageSize.toString());

    if (kind) {
      params = params.set('kind', kind);
    }

    return this.http.get<PaginatedResult<Campaign>>(this.baseUrl, { params });
  }

  getCampaign(id: string): Observable<Campaign> {
    return this.http.get<Campaign>(`${this.baseUrl}/${id}`);
  }

  createCampaign(request: CreateCampaignRequest): Observable<Campaign> {
    return this.http.post<Campaign>(this.baseUrl, request);
  }

  scheduleCampaign(id: string, request: ScheduleCampaignRequest): Observable<Campaign> {
    return this.http.post<Campaign>(`${this.baseUrl}/${id}/schedule`, request);
  }

  pauseCampaign(id: string): Observable<Campaign> {
    return this.http.post<Campaign>(`${this.baseUrl}/${id}/pause`, {});
  }

  resumeCampaign(id: string): Observable<Campaign> {
    return this.http.post<Campaign>(`${this.baseUrl}/${id}/resume`, {});
  }

  cancelCampaign(id: string): Observable<Campaign> {
    return this.http.post<Campaign>(`${this.baseUrl}/${id}/cancel`, {});
  }
}
