import { Component, OnInit, inject, signal, computed, DestroyRef, ChangeDetectionStrategy } from '@angular/core';
import { DatePipe, DecimalPipe, NgClass } from '@angular/common';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { forkJoin, of, Subscription } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatCardModule } from '@angular/material/card';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatTabsModule } from '@angular/material/tabs';
import { MatMenuModule } from '@angular/material/menu';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import {
  CampaignAnalyticsService,
  CampaignExecutiveSummary,
  CampaignRecipientEngagement,
  CampaignSnapshot,
  CampaignSummary,
  ExecutiveVerdict,
  InsightSentiment,
  LinkHeatmapDistribution,
  LinkSummary,
  RecipientEngagementFilter,
  RecommendationPriority
} from './analytics.service';
import { CampaignsService } from '../campaigns.service';
import { Campaign, CampaignStatus } from '../models/campaign.model';
import { TemplatesService } from '../../templates/templates.service';
import { EmailTemplate } from '../../templates/models/template.model';
import { SegmentsService } from '../../segments/segments.service';
import { Criteria, Segment } from '../../segments/models/segment.model';
import {
  SegmentFormDialogComponent,
  SegmentFormDialogData
} from '../../segments/form/segment-form-dialog.component';
import { NotificationService } from '../../../shared/services/notification.service';
import { ExportRunnerService } from '../../../shared/exports/export-runner.service';
import { StatCardComponent } from '../../../shared/components/stat-card/stat-card.component';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';
import { bindRouteIdAndReturnUrl, navigateBackOrDefault } from '../../../shared/utils/route-navigation.util';

export type CampaignSegmentPreset =
  | 'opened'
  | 'not-opened'
  | 'clicked'
  | 'opened-not-clicked'
  | 'failed';

@Component({
  selector: 'app-campaign-analytics',
  standalone: true,
  imports: [
    DatePipe,
    DecimalPipe,
    NgClass,
    RouterLink,
    MatCardModule,
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    MatTabsModule,
    MatMenuModule,
    MatDialogModule,
    StatCardComponent,
    PaginationComponent
  ],
  templateUrl: './campaign-analytics.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './campaign-analytics.component.scss'
})
export class CampaignAnalyticsComponent implements OnInit {
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private sanitizer = inject(DomSanitizer);
  private analyticsService = inject(CampaignAnalyticsService);
  private campaignsService = inject(CampaignsService);
  private templatesService = inject(TemplatesService);
  private segmentsService = inject(SegmentsService);
  private dialog = inject(MatDialog);
  private notifications = inject(NotificationService);
  private exportRunner = inject(ExportRunnerService);
  private destroyRef = inject(DestroyRef);

  campaignId = signal('');
  returnUrl = signal<string | null>(null);
  isLoading = signal(false);
  hasError = signal(false);
  isLiveStreaming = signal(false);

  campaign = signal<Campaign | null>(null);
  summary = signal<CampaignSummary | null>(null);
  snapshot = signal<CampaignSnapshot | null>(null);
  links = signal<LinkSummary[]>([]);
  executiveSummary = signal<CampaignExecutiveSummary | null>(null);
  isRegeneratingSummary = signal(false);
  regenerationError = signal<string | null>(null);
  liveCompleted = signal(false);

  readonly isCampaignCompleted = computed(
    () =>
      this.campaign()?.status === 'Completed' ||
      this.liveCompleted() ||
      this.executiveSummary()?.status === 'Completed'
  );

  readonly linkHeatmapDistribution = computed<LinkHeatmapDistribution[]>(
    () => this.executiveSummary()?.metrics.linkDistribution ?? []
  );

  template = signal<EmailTemplate | null>(null);
  templateHtml = signal<string>('');
  isLoadingTemplate = signal(false);
  previewViewport = signal<'desktop' | 'mobile'>('desktop');

  segmentName = signal<string>('');

  // Recipients table state
  recipients = signal<CampaignRecipientEngagement[]>([]);
  recipientsFilter = signal<RecipientEngagementFilter>('all');
  recipientsPage = signal(1);
  recipientsPageSize = signal(10);
  recipientsTotalItems = signal(0);
  recipientsTotalPages = signal(0);
  isLoadingRecipients = signal(false);

  selectedTabIndex = signal(0);

  readonly recipientColumns = ['contact', 'delivery', 'opened', 'clicked'];
  readonly linkColumns = ['originalUrl', 'totalClicks', 'uniqueClicks', 'actions'];

  readonly emailsSentCount = computed(() => {
    const s = this.summary();
    const c = this.campaign();
    return Math.max(s?.emailsSent ?? 0, c?.emailsSent ?? 0);
  });

  readonly totalRecipientsCount = computed(() => {
    const snap = this.snapshot();
    const c = this.campaign();
    return Math.max(snap?.recipientCount ?? 0, c?.totalRecipients ?? 0, this.recipientsTotalItems());
  });

  readonly openRateBadge = computed(() => {
    const sent = this.emailsSentCount();
    const uniqueOpens = this.summary()?.uniqueOpens ?? 0;
    if (sent <= 0) return '0%';
    return `${Math.min(100, Math.round((uniqueOpens / sent) * 100))}%`;
  });

  readonly clickRateBadge = computed(() => {
    const sent = this.emailsSentCount();
    const uniqueClicks = this.summary()?.uniqueClicks ?? 0;
    if (sent <= 0) return '0%';
    return `${Math.min(100, Math.round((uniqueClicks / sent) * 100))}%`;
  });

  readonly trustedTemplateHtml = computed<SafeHtml>(() => {
    const rawHtml = this.templateHtml();
    if (!rawHtml) return '';
    const cleanHtml = rawHtml.replace(/<script\b[^<]*(?:(?!<\/script>)<[^<]*)*<\/script>/gi, '');
    return this.sanitizer.bypassSecurityTrustHtml(cleanHtml);
  });

  ngOnInit(): void {
    bindRouteIdAndReturnUrl(this.route, this.destroyRef, this.returnUrl, id => {
      this.campaignId.set(id);
      if (!id) {
        this.hasError.set(true);
        return;
      }
      this.loadAnalytics(id);
    });
  }

  goBack(): void {
    navigateBackOrDefault(this.router, this.returnUrl(), ['/campaigns']);
  }

  exportCampaignExcel(): void {
    const id = this.campaignId();
    if (!id) return;

    const name = this.campaign()?.name || this.snapshot()?.campaignName;
    this.exportRunner.startExport({
      startUrl: `/api/analytics/campaigns/${id}/export/excel`,
      streamUrlForJob: jobId => `/api/analytics/exports/${jobId}/stream`,
      title: name ? `Export "${name}" (Excel)` : 'Export Campaign Analytics (Excel)'
    });
  }

  loadAnalytics(campaignId: string): void {
    this.isLoading.set(true);
    this.hasError.set(false);
    this.liveCompleted.set(false);

    forkJoin({
      campaign: this.campaignsService.getCampaign(campaignId).pipe(
        catchError(() => of(null))
      ),
      summary: this.analyticsService.getCampaignSummary(campaignId).pipe(
        catchError(() => of(null))
      ),
      snapshot: this.analyticsService.getCampaignSnapshot(campaignId).pipe(
        catchError(() => of(null))
      ),
      links: this.analyticsService.getLinkSummaries(campaignId).pipe(
        catchError(() => of([] as LinkSummary[]))
      ),
      executiveSummary: this.analyticsService.getExecutiveSummary(campaignId).pipe(
        catchError(() => of(null))
      )
    })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ campaign, summary, snapshot, links, executiveSummary }) => {
          if (!campaign && !summary && !snapshot) {
            this.hasError.set(true);
            this.isLoading.set(false);
            return;
          }

          this.campaign.set(campaign);
          this.summary.set(summary);
          this.snapshot.set(snapshot);
          this.links.set(links);
          this.executiveSummary.set(executiveSummary);

          if (snapshot?.segmentName) {
            this.segmentName.set(snapshot.segmentName);
          } else if (campaign?.segmentId) {
            this.loadSegmentMetadata(campaign.segmentId);
          }

          if (snapshot?.htmlTemplate) {
            this.templateHtml.set(snapshot.htmlTemplate);
          }

          const resolvedTemplateId = snapshot?.templateId || campaign?.templateId;
          if (resolvedTemplateId && resolvedTemplateId !== '00000000-0000-0000-0000-000000000000') {
            this.loadTemplateDetails(resolvedTemplateId, !snapshot?.htmlTemplate);
          }

          this.isLoading.set(false);
          this.loadRecipients();
          this.subscribeToLiveStream(campaignId);
        },
        error: () => {
          this.hasError.set(true);
          this.isLoading.set(false);
        }
      });
  }

  private liveSub?: Subscription;

  private subscribeToLiveStream(campaignId: string): void {
    this.liveSub?.unsubscribe();
    this.liveSub = this.analyticsService
      .streamCampaignMetrics(campaignId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: live => {
          this.isLiveStreaming.set(true);

          this.summary.set({
            campaignId: live.campaignId,
            tenantId: live.tenantId,
            emailsSent: live.emailsSent,
            emailsOpened: live.emailsOpened,
            uniqueOpens: live.uniqueOpens,
            totalClicks: live.totalClicks,
            uniqueClicks: live.uniqueClicks
          });

          if (live.links && live.links.length > 0) {
            this.links.set(live.links);
          }

          if (live.isCompleted) {
            this.liveCompleted.set(true);
          }

          if (live.executiveSummary) {
            this.executiveSummary.set(live.executiveSummary);
          }

          this.campaign.update(current => {
            if (!current) return current;
            return {
              ...current,
              emailsSent: live.emailsSent,
              emailsFailed: live.emailsFailed,
              status: live.isCompleted ? 'Completed' : current.status
            };
          });
        },
        error: err => {
          this.isLiveStreaming.set(false);
          console.warn('Real-time campaign metrics stream disconnected:', err);
        },
        complete: () => {
          this.isLiveStreaming.set(false);
        }
      });
  }

  private loadSegmentMetadata(segmentId: string): void {
    this.segmentsService
      .getSegment(segmentId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: segment => this.segmentName.set(segment.name),
        error: () => {}
      });
  }

  private loadTemplateDetails(templateId: string, fetchHtmlContent: boolean): void {
    this.templatesService
      .getTemplate(templateId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: template => this.template.set(template),
        error: () => {}
      });

    if (fetchHtmlContent) {
      this.isLoadingTemplate.set(true);
      this.templatesService
        .getTemplateContent(templateId)
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe({
          next: content => {
            if (content.html && !this.templateHtml()) {
              this.templateHtml.set(content.html);
            }
            this.isLoadingTemplate.set(false);
          },
          error: () => this.isLoadingTemplate.set(false)
        });
    }
  }

  loadRecipients(): void {
    const id = this.campaignId();
    if (!id) return;

    this.isLoadingRecipients.set(true);
    this.analyticsService
      .getCampaignRecipients(
        id,
        this.recipientsPage(),
        this.recipientsPageSize(),
        this.recipientsFilter()
      )
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: result => {
          this.recipients.set(result.items);
          this.recipientsTotalItems.set(result.totalCount);
          this.recipientsTotalPages.set(result.totalPages);
          this.isLoadingRecipients.set(false);
        },
        error: () => {
          this.recipients.set([]);
          this.isLoadingRecipients.set(false);
        }
      });
  }

  onFilterChange(filter: RecipientEngagementFilter): void {
    if (this.recipientsFilter() === filter) return;
    this.recipientsFilter.set(filter);
    this.recipientsPage.set(1);
    this.loadRecipients();
  }

  onRecipientsPageChange(page: number): void {
    this.recipientsPage.set(page);
    this.loadRecipients();
  }

  onRecipientsPageSizeChange(size: number): void {
    this.recipientsPageSize.set(size);
    this.recipientsPage.set(1);
    this.loadRecipients();
  }

  viewTemplateTab(): void {
    this.selectedTabIndex.set(1);
  }

  openTemplateEditor(): void {
    const tmpl = this.template();
    const templateId = tmpl?.id || this.snapshot()?.templateId || this.campaign()?.templateId;
    if (!templateId) return;

    if (tmpl && !tmpl.isVisualTemplate) {
      void this.router.navigate(['/templates', templateId, 'content']);
    } else {
      void this.router.navigate(['/templates', templateId, 'editor']);
    }
  }

  getStatusClass(status?: CampaignStatus): string {
    if (!status) return 'status-draft';
    return `status-${status.toLowerCase()}`;
  }

  getContactDisplayName(recipient: CampaignRecipientEngagement): string {
    const full = [recipient.firstName, recipient.lastName].filter(Boolean).join(' ').trim();
    return full || '—';
  }

  regenerateExecutiveSummary(): void {
    const id = this.campaignId();
    if (!id || this.isRegeneratingSummary()) return;

    this.isRegeneratingSummary.set(true);
    this.regenerationError.set(null);
    this.analyticsService
      .generateExecutiveSummary(id, true)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: summary => {
          const prior = this.executiveSummary();
          if (
            prior?.status === 'Completed' &&
            (summary.status === 'Failed' || summary.status === 'Unavailable')
          ) {
            this.regenerationError.set(
              summary.failureReason ||
                'Unable to regenerate executive summary. Showing the previous summary.'
            );
          } else {
            this.executiveSummary.set(summary);
            this.regenerationError.set(null);
          }
          this.isRegeneratingSummary.set(false);
        },
        error: () => {
          this.regenerationError.set(
            'Unable to regenerate executive summary right now. Please try again later.'
          );
          this.isRegeneratingSummary.set(false);
        }
      });
  }

  getVerdictLabel(verdict?: ExecutiveVerdict | null): string {
    switch (verdict) {
      case 'Strong':
        return 'Strong';
      case 'Healthy':
        return 'Healthy';
      case 'NeedsAttention':
        return 'Needs Attention';
      case 'Underperforming':
        return 'Underperforming';
      default:
        return '';
    }
  }

  getVerdictClass(verdict?: ExecutiveVerdict | null): string {
    return verdict ? `verdict-${verdict.toLowerCase()}` : '';
  }

  getSentimentIcon(sentiment: InsightSentiment): string {
    switch (sentiment) {
      case 'Positive':
        return 'trending_up';
      case 'Warning':
        return 'warning_amber';
      default:
        return 'info';
    }
  }

  getSentimentClass(sentiment: InsightSentiment): string {
    return `sentiment-${sentiment.toLowerCase()}`;
  }

  getPriorityClass(priority: RecommendationPriority): string {
    return `priority-${priority.toLowerCase()}`;
  }

  clampPercent(value: number): number {
    if (Number.isNaN(value) || value < 0) return 0;
    return Math.min(100, value);
  }

  openCreateSegmentDialog(preset: CampaignSegmentPreset): void {
    const id = this.campaignId();
    if (!id) return;

    const campaignName = this.campaign()?.name || this.snapshot()?.campaignName || 'Campaign';
    const { name, criteria } = this.buildPresetSegmentConfig(preset, campaignName, id);
    this.openSegmentDialog(name, criteria);
  }

  openCreateLinkSegmentDialog(link: { linkId: string; originalUrl: string }): void {
    const id = this.campaignId();
    if (!id) return;

    const campaignName = this.campaign()?.name || this.snapshot()?.campaignName || 'Campaign';
    const shortUrl = this.formatShortUrl(link.originalUrl);
    const initialName = `${campaignName} - Clicked ${shortUrl}`;
    const initialCriteria: Criteria = {
      segmentOperation: 'And',
      subCriteria: [
        {
          field: 'id',
          operation: 'HasClickedSpecificLink',
          value: `${id}:${link.linkId}`
        }
      ]
    };

    this.openSegmentDialog(initialName, initialCriteria);
  }

  private openSegmentDialog(initialName: string, initialCriteria: Criteria): void {
    const dialogRef = this.dialog.open<
      SegmentFormDialogComponent,
      SegmentFormDialogData,
      Segment | undefined
    >(SegmentFormDialogComponent, {
      width: '720px',
      data: {
        segment: null,
        initialName,
        initialCriteria
      }
    });

    dialogRef
      .afterClosed()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(created => {
        if (created) {
          this.notifications.success(`Segment "${created.name}" created successfully`);
        }
      });
  }

  private buildPresetSegmentConfig(
    preset: CampaignSegmentPreset,
    campaignName: string,
    campaignId: string
  ): { name: string; criteria: Criteria } {
    switch (preset) {
      case 'opened':
        return {
          name: `${campaignName} - Opened`,
          criteria: {
            segmentOperation: 'And',
            subCriteria: [{ field: 'id', operation: 'HasOpenedCampaign', value: campaignId }]
          }
        };
      case 'not-opened':
        return {
          name: `${campaignName} - Did Not Open`,
          criteria: {
            segmentOperation: 'And',
            subCriteria: [{ field: 'id', operation: 'HasNotOpenedCampaign', value: campaignId }]
          }
        };
      case 'clicked':
        return {
          name: `${campaignName} - Clicked Any Link`,
          criteria: {
            segmentOperation: 'And',
            subCriteria: [{ field: 'id', operation: 'HasClickedLink', value: campaignId }]
          }
        };
      case 'opened-not-clicked':
        return {
          name: `${campaignName} - Opened Without Clicking`,
          criteria: {
            segmentOperation: 'And',
            subCriteria: [
              { field: 'id', operation: 'HasOpenedCampaign', value: campaignId },
              { field: 'id', operation: 'HasNotClickedLink', value: campaignId }
            ]
          }
        };
      case 'failed':
        return {
          name: `${campaignName} - Delivery Failed`,
          criteria: {
            segmentOperation: 'And',
            subCriteria: [{ field: 'id', operation: 'HasFailedCampaignDelivery', value: campaignId }]
          }
        };
    }
  }

  private formatShortUrl(rawUrl: string): string {
    try {
      const parsed = new URL(rawUrl);
      const path = parsed.pathname === '/' ? '' : parsed.pathname;
      const combined = `${parsed.hostname}${path}`;
      return combined.length > 50 ? `${combined.slice(0, 47)}...` : combined;
    } catch {
      return rawUrl.length > 50 ? `${rawUrl.slice(0, 47)}...` : rawUrl;
    }
  }
}
