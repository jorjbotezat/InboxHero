import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { PaginatedResult } from '../../../core/models/paginated-result.model';
import { SseClientService } from '../../../shared/services/sse-client.service';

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

export type ExecutiveSummaryStatus =
  | 'NotGenerated'
  | 'Generating'
  | 'Completed'
  | 'Unavailable'
  | 'Failed';

export type ExecutiveVerdict =
  | 'Strong'
  | 'Healthy'
  | 'NeedsAttention'
  | 'Underperforming';

export type InsightSentiment = 'Positive' | 'Neutral' | 'Warning';

export type RecommendationPriority = 'High' | 'Medium' | 'Low';

export interface LinkHeatmapDistribution {
  linkId: string;
  originalUrl: string;
  totalClicks: number;
  uniqueClicks: number;
  clickSharePercent: number;
  linkCtrPercent: number;
}

export interface ExecutiveSummaryMetrics {
  totalRecipients: number;
  emailsSent: number;
  emailsFailed: number;
  deliveryRatePercent: number;
  bounceFailureRatePercent: number;
  totalOpens: number;
  uniqueOpens: number;
  openRatePercent: number;
  totalClicks: number;
  uniqueClicks: number;
  clickThroughRatePercent: number;
  clickToOpenRatePercent: number;
  linkDistribution: LinkHeatmapDistribution[];
}

export interface EngagementHighlight {
  title: string;
  detail: string;
  sentiment: InsightSentiment;
}

export interface ActionableRecommendation {
  title: string;
  action: string;
  expectedImpact: string;
  priority: RecommendationPriority;
}

export interface CampaignExecutiveSummary {
  campaignId: string;
  status: ExecutiveSummaryStatus;
  verdict?: ExecutiveVerdict | null;
  headline: string;
  overview: string;
  highlights: EngagementHighlight[];
  linkTakeaways: string[];
  recommendations: ActionableRecommendation[];
  metrics: ExecutiveSummaryMetrics;
  modelId?: string | null;
  failureReason?: string | null;
  generatedAt?: string | null;
}

export interface CampaignLiveMetrics {
  campaignId: string;
  tenantId: string;
  emailsSent: number;
  emailsFailed: number;
  emailsOpened: number;
  uniqueOpens: number;
  totalClicks: number;
  uniqueClicks: number;
  isCompleted: boolean;
  timestamp: string;
  links: LinkSummary[];
  executiveSummary?: CampaignExecutiveSummary | null;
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
  private readonly http = inject(HttpClient);
  private readonly sseClient = inject(SseClientService);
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

  getExecutiveSummary(campaignId: string): Observable<CampaignExecutiveSummary> {
    return this.http.get<CampaignExecutiveSummary>(`${this.baseUrl}/${campaignId}/executive-summary`);
  }

  generateExecutiveSummary(
    campaignId: string,
    forceRegenerate = true
  ): Observable<CampaignExecutiveSummary> {
    return this.http.post<CampaignExecutiveSummary>(
      `${this.baseUrl}/${campaignId}/executive-summary`,
      { forceRegenerate }
    );
  }

  streamCampaignMetrics(campaignId: string): Observable<CampaignLiveMetrics> {
    return this.sseClient.stream<CampaignLiveMetrics>(`${this.baseUrl}/${campaignId}/stream`, {
      completeOn404: true,
      retryDelayMs: 2000
    });
  }

  streamTenantCampaignMetrics(): Observable<CampaignLiveMetrics> {
    return this.sseClient.stream<CampaignLiveMetrics>(`${this.baseUrl}/stream`, {
      completeOn404: true,
      retryDelayMs: 2000
    });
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
