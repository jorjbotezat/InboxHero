import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { PaginatedResult } from '../../../core/models/paginated-result.model';
import { AuthService } from '../../../core/auth/auth.service';
import { environment } from '../../../../environments/environment';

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
  private http = inject(HttpClient);
  private authService = inject(AuthService);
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
    return this.createSseStream<CampaignLiveMetrics>(`${this.baseUrl}/${campaignId}/stream`);
  }

  streamTenantCampaignMetrics(): Observable<CampaignLiveMetrics> {
    return this.createSseStream<CampaignLiveMetrics>(`${this.baseUrl}/stream`);
  }

  private createSseStream<T>(relativeUrl: string): Observable<T> {
    return new Observable<T>(subscriber => {
      const controller = new AbortController();
      const headers: Record<string, string> = {
        Accept: 'text/event-stream'
      };
      const token = this.authService.getAccessToken();
      if (token) {
        headers['Authorization'] = `Bearer ${token}`;
      }
      const tenantId = this.authService.currentTenantId();
      if (tenantId) {
        headers['X-Tenant-Id'] = tenantId;
      }

      const fullUrl = `${environment.apiUrl}${relativeUrl}`;

      void (async () => {
        while (!controller.signal.aborted && !subscriber.closed) {
          try {
            const response = await fetch(fullUrl, {
              method: 'GET',
              headers,
              signal: controller.signal
            });

            if (!response.ok || !response.body) {
              if (response.status === 404) {
                subscriber.complete();
                return;
              }
              throw new Error(`SSE stream failed: ${response.status} ${response.statusText}`);
            }

            const reader = response.body.getReader();
            const decoder = new TextDecoder('utf-8');
            let buffer = '';

            while (!subscriber.closed && !controller.signal.aborted) {
              const { done, value } = await reader.read();
              if (done) {
                break;
              }

              buffer += decoder.decode(value, { stream: true });
              const lines = buffer.split('\n');
              buffer = lines.pop() ?? '';

              for (const line of lines) {
                const trimmed = line.trim();
                if (trimmed.startsWith('data:')) {
                  const jsonStr = trimmed.substring(5).trim();
                  if (jsonStr) {
                    try {
                      const data = JSON.parse(jsonStr) as T;
                      subscriber.next(data);
                    } catch {
                      // Ignore keep-alives or non-JSON payloads
                    }
                  }
                }
              }
            }
          } catch (err: any) {
            if (err.name === 'AbortError' || controller.signal.aborted || subscriber.closed) {
              break;
            }
            // Wait 2s before auto-reconnecting
            await new Promise(resolve => setTimeout(resolve, 2000));
          }
        }
      })();

      return () => {
        controller.abort();
      };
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
