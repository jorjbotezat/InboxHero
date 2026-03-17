import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';

export interface CampaignSummary {
  campaignId: string;
  tenantId: string;
  emailsSent: number;
  emailsOpened: number;
  uniqueOpens: number;
  totalClicks: number;
  uniqueClicks: number;
}

export interface LinkSummary {
  campaignId: string;
  linkId: string;
  totalClicks: number;
  uniqueClicks: number;
}

@Injectable({ providedIn: 'root' })
export class CampaignAnalyticsService {
  private http = inject(HttpClient);
  private readonly baseUrl = '/api/analytics/campaigns';

  getCampaignSummary(campaignId: string): Observable<CampaignSummary> {
    return this.http.get<CampaignSummary>(`${this.baseUrl}/${campaignId}`);
  }

  getLinkSummaries(campaignId: string, page: number, pageSize: number): Observable<LinkSummary[]> {
    const params = new HttpParams()
      .set('page', page)
      .set('pageSize', pageSize);
    return this.http.get<LinkSummary[]>(`${this.baseUrl}/${campaignId}/links`, { params });
  }
}
