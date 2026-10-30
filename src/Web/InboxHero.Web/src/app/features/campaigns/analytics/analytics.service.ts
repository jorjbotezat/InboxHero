import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { PaginatedResult } from '../../../core/models/paginated-result.model';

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
  originalUrl: string;
  totalClicks: number;
  uniqueClicks: number;
}

export interface CampaignSnapshot {
  campaignId: string;
  tenantId: string;
  campaignName: string;
  fromName: string;
  fromEmail: string;
  subject: string;
  segmentId: string;
  segmentName: string;
  templateId: string;
  htmlTemplate: string;
  recipientCount: number;
  createdAt: string;
}

export type RecipientEngagementFilter = 'all' | 'sent' | 'opened' | 'clicked' | 'failed';

export interface CampaignRecipientEngagement {
  contactId: string;
  email: string;
  firstName?: string;
  lastName?: string;
  company?: string;
  deliveryStatus: 'Sent' | 'Failed' | 'Pending';
  sentAt?: string;
  openCount: number;
  firstOpenedAt?: string;
  lastOpenedAt?: string;
  clickCount: number;
  lastClickedAt?: string;
  clickedUrls: string[];
}

export interface ContactCampaignLinkClick {
  linkId?: string;
  url: string;
  clickCount: number;
  firstClickedAt: string;
  lastClickedAt: string;
  clickTimestamps: string[];
}

export interface ContactCampaignEngagement {
  campaignId: string;
  deliveryStatus: 'Sent' | 'Failed' | 'Pending';
  sentAt?: string;
  campaignCreatedAt: string;
  hasOpened: boolean;
  openCount: number;
  firstOpenedAt?: string;
  lastOpenedAt?: string;
  openTimestamps: string[];
  hasClicked: boolean;
  totalClicks: number;
  lastClickedAt?: string;
  clickedLinks: ContactCampaignLinkClick[];
}

@Injectable({ providedIn: 'root' })
export class CampaignAnalyticsService {
  private http = inject(HttpClient);
  private readonly baseUrl = '/analytics/campaigns';

  getCampaignSummary(campaignId: string): Observable<CampaignSummary> {
    return this.http.get<CampaignSummary>(`${this.baseUrl}/${campaignId}`);
  }

  getLinkSummaries(campaignId: string): Observable<LinkSummary[]> {
    return this.http.get<LinkSummary[]>(`${this.baseUrl}/${campaignId}/links`);
  }

  getCampaignSnapshot(campaignId: string): Observable<CampaignSnapshot> {
    return this.http.get<CampaignSnapshot>(`${this.baseUrl}/${campaignId}/snapshot`);
  }

  getCampaignRecipients(
    campaignId: string,
    page = 1,
    pageSize = 10,
    filter: RecipientEngagementFilter = 'all'
  ): Observable<PaginatedResult<CampaignRecipientEngagement>> {
    let params = new HttpParams()
      .set('page', page.toString())
      .set('pageSize', pageSize.toString());

    if (filter && filter !== 'all') {
      params = params.set('filter', filter);
    }

    return this.http.get<PaginatedResult<CampaignRecipientEngagement>>(
      `${this.baseUrl}/${campaignId}/recipients`,
      { params }
    );
  }

  getContactCampaigns(contactId: string): Observable<ContactCampaignEngagement[]> {
    return this.http.get<ContactCampaignEngagement[]>(`/analytics/contacts/${contactId}/campaigns`);
  }
}
