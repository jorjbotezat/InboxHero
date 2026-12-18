import { TestBed } from '@angular/core/testing';
import { provideHttpClient, withXhr } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { MatDialog, MatDialogRef } from '@angular/material/dialog';
import { of, Subject, EMPTY } from 'rxjs';
import { CampaignAnalyticsComponent, CampaignSegmentPreset } from './campaign-analytics.component';
import {
  CampaignAnalyticsService,
  CampaignExecutiveSummary,
  CampaignLiveMetrics
} from './analytics.service';
import { SegmentFormDialogComponent } from '../../segments/form/segment-form-dialog.component';
import { NotificationService } from '../../../shared/services/notification.service';
import { AuthService } from '../../../core/auth/auth.service';

const completedExecutiveSummary: CampaignExecutiveSummary = {
  campaignId: 'camp-1',
  status: 'Completed',
  verdict: 'Strong',
  headline: 'Strong launch engagement with 50% open rate and concentrated promo link clicks.',
  overview: 'Autumn Launch achieved 100% delivery with healthy recipient engagement across VIP customers.',
  highlights: [
    {
      title: 'High Open Rate',
      detail: '50.0% of delivered contacts opened the email.',
      sentiment: 'Positive'
    },
    {
      title: 'Strong Click-to-Open Ratio',
      detail: '100.0% of openers clicked through to the promo page.',
      sentiment: 'Positive'
    }
  ],
  linkTakeaways: [
    'https://inboxhero.local/promo captured 100% of total clicks.'
  ],
  recommendations: [
    {
      title: 'Add a secondary CTA',
      action: 'Place a secondary link higher in the layout to capture early skimmers.',
      expectedImpact: 'Increase unique clicks by 10-15%.',
      priority: 'High'
    }
  ],
  metrics: {
    totalRecipients: 2,
    emailsSent: 2,
    emailsFailed: 0,
    deliveryRatePercent: 100,
    bounceFailureRatePercent: 0,
    totalOpens: 3,
    uniqueOpens: 1,
    openRatePercent: 50,
    totalClicks: 2,
    uniqueClicks: 1,
    clickThroughRatePercent: 50,
    clickToOpenRatePercent: 100,
    linkDistribution: [
      {
        linkId: 'link-1',
        originalUrl: 'https://inboxhero.local/promo',
        totalClicks: 2,
        uniqueClicks: 1,
        clickSharePercent: 100,
        linkCtrPercent: 50
      }
    ]
  },
  modelId: 'gemini-2.5-flash',
  failureReason: null,
  generatedAt: '2026-10-25T10:06:00Z'
};

describe('CampaignAnalyticsComponent', () => {
  let httpTesting: HttpTestingController;
  let analyticsService: CampaignAnalyticsService;
  let streamSpy: ReturnType<typeof vi.spyOn>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [CampaignAnalyticsComponent],
      providers: [
        provideHttpClient(withXhr()),
        provideHttpClientTesting(),
        provideRouter([]),
        {
          provide: AuthService,
          useValue: {
            getAccessToken: () => 'test-token',
            currentTenantId: () => 'tenant-1'
          }
        },
        {
          provide: ActivatedRoute,
          useValue: {
            paramMap: of(convertToParamMap({ id: 'camp-1' })),
            snapshot: {
              paramMap: convertToParamMap({ id: 'camp-1' })
            }
          }
        }
      ]
    }).compileComponents();

    httpTesting = TestBed.inject(HttpTestingController);
    analyticsService = TestBed.inject(CampaignAnalyticsService);
    streamSpy = vi.spyOn(analyticsService, 'streamCampaignMetrics').mockReturnValue(EMPTY);
  });

  afterEach(() => {
    httpTesting.verify();
  });

  function flushInitialAnalyticsRequests(
    executiveSummary: CampaignExecutiveSummary,
    campaignStatus: 'Completed' | 'Running' = 'Completed'
  ): void {
    httpTesting.expectOne('/campaigns/camp-1').flush({
      id: 'camp-1',
      tenantId: 'tenant-1',
      name: 'Autumn Launch',
      templateId: 'tmpl-1',
      segmentId: 'seg-1',
      fromName: 'InboxHero Team',
      fromEmail: 'hello@inboxhero.local',
      subject: 'Welcome to Autumn Launch',
      status: campaignStatus,
      totalRecipients: 2,
      emailsSent: 2,
      emailsFailed: 0,
      createdAt: '2026-10-25T10:00:00Z',
      completedAt: campaignStatus === 'Completed' ? '2026-10-25T10:05:00Z' : null
    });

    httpTesting.expectOne('/analytics/campaigns/camp-1').flush({
      campaignId: 'camp-1',
      tenantId: 'tenant-1',
      emailsSent: 2,
      emailsOpened: 3,
      uniqueOpens: 1,
      totalClicks: 2,
      uniqueClicks: 1
    });

    httpTesting.expectOne('/analytics/campaigns/camp-1/snapshot').flush({
      campaignId: 'camp-1',
      tenantId: 'tenant-1',
      campaignName: 'Autumn Launch',
      fromName: 'InboxHero Team',
      fromEmail: 'hello@inboxhero.local',
      subject: 'Welcome to Autumn Launch',
      segmentId: 'seg-1',
      segmentName: 'VIP Customers',
      templateId: 'tmpl-1',
      htmlTemplate:
        '<html><head><style>body { color: #0f766e; }</style></head><body><h1>Hello VIP!</h1><script>alert(1)</script></body></html>',
      recipientCount: 2,
      createdAt: '2026-10-25T10:00:00Z'
    });

    httpTesting.expectOne('/analytics/campaigns/camp-1/links').flush([
      {
        campaignId: 'camp-1',
        linkId: 'link-1',
        originalUrl: 'https://inboxhero.local/promo',
        totalClicks: 2,
        uniqueClicks: 1
      }
    ]);

    httpTesting.expectOne('/analytics/campaigns/camp-1/executive-summary').flush(executiveSummary);

    httpTesting.expectOne('/templates/tmpl-1').flush({
      id: 'tmpl-1',
      tenantId: 'tenant-1',
      name: 'Autumn Promo Template',
      subject: 'Welcome to Autumn Launch',
      isDraft: false,
      isDeleted: false,
      isVisualTemplate: true,
      hasContent: true,
      createdAt: '2026-10-20T10:00:00Z'
    });

    const recipientsReq = httpTesting.expectOne(
      req =>
        req.url === '/analytics/campaigns/camp-1/recipients' &&
        req.params.get('page') === '1' &&
        req.params.get('pageSize') === '10' &&
        !req.params.has('filter')
    );
    recipientsReq.flush({
      items: [
        {
          contactId: 'contact-1',
          email: 'alice@example.com',
          firstName: 'Alice',
          lastName: 'Smith',
          company: 'Acme Corp',
          deliveryStatus: 'Sent',
          sentAt: '2026-10-25T10:01:00Z',
          openCount: 3,
          firstOpenedAt: '2026-10-25T10:02:00Z',
          lastOpenedAt: '2026-10-25T10:10:00Z',
          clickCount: 2,
          lastClickedAt: '2026-10-25T10:03:00Z',
          clickedUrls: ['https://inboxhero.local/promo']
        }
      ],
      page: 1,
      pageSize: 10,
      totalCount: 1,
      totalPages: 1,
      hasPreviousPage: false,
      hasNextPage: false
    });
  }

  it('loads campaign status, snapshot, template used, and recipient engagement', async () => {
    const fixture = TestBed.createComponent(CampaignAnalyticsComponent);
    fixture.detectChanges();

    flushInitialAnalyticsRequests(completedExecutiveSummary);

    fixture.detectChanges();
    await fixture.whenStable();

    const component = fixture.componentInstance;
    expect(component.campaign()?.status).toBe('Completed');
    expect(component.segmentName()).toBe('VIP Customers');
    expect(component.template()?.name).toBe('Autumn Promo Template');
    expect(component.templateHtml()).toContain('Hello VIP!');
    expect(component.recipients().length).toBe(1);
    expect(component.recipients()[0].email).toBe('alice@example.com');
    expect(component.openRateBadge()).toBe('50%');
    expect(component.clickRateBadge()).toBe('50%');

    // Test filtering by "opened"
    component.onFilterChange('opened');
    const openedReq = httpTesting.expectOne(
      req =>
        req.url === '/analytics/campaigns/camp-1/recipients' &&
        req.params.get('filter') === 'opened'
    );
    openedReq.flush({
      items: [],
      page: 1,
      pageSize: 10,
      totalCount: 0,
      totalPages: 0,
      hasPreviousPage: false,
      hasNextPage: false
    });

    expect(component.recipientsFilter()).toBe('opened');
  });

  it('renders campaign template preview in a sandboxed iframe with Angular-sanitized [srcdoc]', async () => {
    const fixture = TestBed.createComponent(CampaignAnalyticsComponent);
    fixture.componentInstance.viewTemplateTab();
    fixture.detectChanges();

    flushInitialAnalyticsRequests(completedExecutiveSummary);

    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    const previewIframe = (fixture.nativeElement as HTMLElement).querySelector(
      'iframe.template-preview-iframe'
    ) as HTMLIFrameElement | null;
    expect(previewIframe).toBeTruthy();
    expect(previewIframe?.getAttribute('sandbox')).toBe('');
    const renderedSrcdoc = previewIframe?.srcdoc ?? previewIframe?.getAttribute('srcdoc') ?? '';
    expect(renderedSrcdoc).toContain('Hello VIP!');
    expect(renderedSrcdoc).not.toContain('<script>');
    expect(renderedSrcdoc).not.toContain('alert(1)');
  });

  it('renders all 4 AI executive summary sections when status is Completed', async () => {
    const fixture = TestBed.createComponent(CampaignAnalyticsComponent);
    fixture.detectChanges();

    flushInitialAnalyticsRequests(completedExecutiveSummary);

    fixture.detectChanges();
    await fixture.whenStable();

    const el = fixture.nativeElement as HTMLElement;
    const text = el.textContent ?? '';
    expect(text).toContain('AI Executive Summary & Actionable Insights');
    expect(text).toContain('1. Executive Overview & Verdict');
    expect(text).toContain(completedExecutiveSummary.headline);
    expect(text).toContain('2. Key Engagement Highlights');
    expect(text).toContain('High Open Rate');
    expect(text).toContain('3. Link Heatmap Takeaways');
    expect(text).toContain('https://inboxhero.local/promo');
    expect(text).toContain('4. Actionable Recommendations');
    expect(text).toContain('Add a secondary CTA');
    expect(el.querySelector('.verdict-chip')?.textContent?.trim()).toBe('Strong');
  });

  it('triggers POST regenerate and updates executive summary signal', async () => {
    const fixture = TestBed.createComponent(CampaignAnalyticsComponent);
    fixture.detectChanges();

    flushInitialAnalyticsRequests(completedExecutiveSummary);

    fixture.detectChanges();
    await fixture.whenStable();

    const component = fixture.componentInstance;
    component.regenerateExecutiveSummary();
    expect(component.isRegeneratingSummary()).toBe(true);

    const postReq = httpTesting.expectOne('/analytics/campaigns/camp-1/executive-summary');
    expect(postReq.request.method).toBe('POST');
    expect(postReq.request.body).toEqual({ forceRegenerate: true });

    const updatedSummary: CampaignExecutiveSummary = {
      ...completedExecutiveSummary,
      verdict: 'Healthy',
      headline: 'Updated regenerated executive headline.'
    };
    postReq.flush(updatedSummary);

    fixture.detectChanges();
    expect(component.isRegeneratingSummary()).toBe(false);
    expect(component.executiveSummary()?.headline).toBe('Updated regenerated executive headline.');
    expect(component.executiveSummary()?.verdict).toBe('Healthy');
  });

  it('renders graceful fallback banner and deterministic metrics when status is Unavailable or Failed', async () => {
    const unavailableSummary: CampaignExecutiveSummary = {
      ...completedExecutiveSummary,
      status: 'Failed',
      verdict: null,
      headline: '',
      overview: '',
      highlights: [],
      linkTakeaways: [],
      recommendations: [],
      failureReason: 'Gemini service timed out.'
    };

    const fixture = TestBed.createComponent(CampaignAnalyticsComponent);
    fixture.detectChanges();

    flushInitialAnalyticsRequests(unavailableSummary);

    fixture.detectChanges();
    await fixture.whenStable();

    const el = fixture.nativeElement as HTMLElement;
    const text = el.textContent ?? '';
    expect(text).toContain('Unable to generate AI narrative insights');
    expect(text).toContain('Gemini service timed out.');
    expect(text).toContain('Delivery Rate');
    expect(text).toContain('100.0%');
    expect(text).toContain('https://inboxhero.local/promo');
    expect(text).toContain('Retry');
  });

  it('reactively updates executiveSummary when SSE stream emits an updated summary', async () => {
    const liveStream$ = new Subject<CampaignLiveMetrics>();
    streamSpy.mockReturnValue(liveStream$.asObservable());

    const fixture = TestBed.createComponent(CampaignAnalyticsComponent);
    fixture.detectChanges();

    const notGenerated: CampaignExecutiveSummary = {
      ...completedExecutiveSummary,
      status: 'NotGenerated',
      verdict: null,
      headline: '',
      overview: '',
      highlights: [],
      linkTakeaways: [],
      recommendations: []
    };
    flushInitialAnalyticsRequests(notGenerated, 'Running');

    fixture.detectChanges();
    await fixture.whenStable();

    const component = fixture.componentInstance;
    expect(component.isCampaignCompleted()).toBe(false);

    liveStream$.next({
      campaignId: 'camp-1',
      tenantId: 'tenant-1',
      emailsSent: 2,
      emailsFailed: 0,
      emailsOpened: 3,
      uniqueOpens: 1,
      totalClicks: 2,
      uniqueClicks: 1,
      isCompleted: true,
      timestamp: '2026-10-25T10:06:00Z',
      links: [],
      executiveSummary: completedExecutiveSummary
    });

    fixture.detectChanges();

    expect(component.liveCompleted()).toBe(true);
    expect(component.isCampaignCompleted()).toBe(true);
    expect(component.executiveSummary()?.status).toBe('Completed');
    expect((fixture.nativeElement as HTMLElement).textContent).toContain(
      completedExecutiveSummary.headline
    );
  });

  it('preserves prior Completed summary and shows inline error if regeneration returns Failed', async () => {
    const fixture = TestBed.createComponent(CampaignAnalyticsComponent);
    fixture.detectChanges();

    flushInitialAnalyticsRequests(completedExecutiveSummary);

    fixture.detectChanges();
    await fixture.whenStable();

    const component = fixture.componentInstance;
    component.regenerateExecutiveSummary();

    const postReq = httpTesting.expectOne('/analytics/campaigns/camp-1/executive-summary');
    postReq.flush({
      ...completedExecutiveSummary,
      status: 'Failed',
      verdict: null,
      headline: '',
      overview: '',
      highlights: [],
      linkTakeaways: [],
      recommendations: [],
      failureReason: 'AI summary generation failed. Please try regenerating later.'
    });

    fixture.detectChanges();
    expect(component.isRegeneratingSummary()).toBe(false);
    expect(component.executiveSummary()?.status).toBe('Completed');
    expect(component.executiveSummary()?.headline).toBe(completedExecutiveSummary.headline);
    expect(component.regenerationError()).toContain('AI summary generation failed.');
  });

  it('renders Create Segment button enabled for completed campaigns and disabled otherwise', async () => {
    const fixture = TestBed.createComponent(CampaignAnalyticsComponent);
    fixture.detectChanges();

    const notGenerated: CampaignExecutiveSummary = {
      ...completedExecutiveSummary,
      status: 'NotGenerated',
      verdict: null,
      headline: '',
      overview: '',
      highlights: [],
      linkTakeaways: [],
      recommendations: []
    };
    flushInitialAnalyticsRequests(notGenerated, 'Running');
    fixture.detectChanges();
    await fixture.whenStable();

    const el = fixture.nativeElement as HTMLElement;
    const findCreateButton = () =>
      Array.from(el.querySelectorAll('.header-actions button')).find(btn =>
        btn.textContent?.includes('Create Segment')
      ) as HTMLButtonElement | undefined;

    const disabledBtn = findCreateButton();
    expect(disabledBtn).toBeTruthy();
    expect(disabledBtn?.disabled).toBe(true);

    fixture.componentInstance.liveCompleted.set(true);
    fixture.detectChanges();

    const enabledBtn = findCreateButton();
    expect(enabledBtn?.disabled).toBe(false);
  });

  it('opens SegmentFormDialogComponent with preset criteria via openCreateSegmentDialog', async () => {
    const fixture = TestBed.createComponent(CampaignAnalyticsComponent);
    fixture.detectChanges();

    flushInitialAnalyticsRequests(completedExecutiveSummary);
    fixture.detectChanges();
    await fixture.whenStable();

    const component = fixture.componentInstance;
    const dialog = fixture.debugElement.injector.get(MatDialog);
    const notifications = TestBed.inject(NotificationService);
    const successSpy = vi.spyOn(notifications, 'success');
    const openSpy = vi.spyOn(dialog, 'open').mockReturnValue({
      afterClosed: () => of({ id: 'seg-new', name: 'Autumn Launch - Opened' })
    } as MatDialogRef<SegmentFormDialogComponent>);

    const expectedCases: {
      preset: CampaignSegmentPreset;
      name: string;
      subCriteria: { field: string; operation: string; value: string }[];
    }[] = [
      {
        preset: 'opened',
        name: 'Autumn Launch - Opened',
        subCriteria: [{ field: 'id', operation: 'HasOpenedCampaign', value: 'camp-1' }]
      },
      {
        preset: 'not-opened',
        name: 'Autumn Launch - Did Not Open',
        subCriteria: [{ field: 'id', operation: 'HasNotOpenedCampaign', value: 'camp-1' }]
      },
      {
        preset: 'clicked',
        name: 'Autumn Launch - Clicked Any Link',
        subCriteria: [{ field: 'id', operation: 'HasClickedLink', value: 'camp-1' }]
      },
      {
        preset: 'opened-not-clicked',
        name: 'Autumn Launch - Opened Without Clicking',
        subCriteria: [
          { field: 'id', operation: 'HasOpenedCampaign', value: 'camp-1' },
          { field: 'id', operation: 'HasNotClickedLink', value: 'camp-1' }
        ]
      },
      {
        preset: 'failed',
        name: 'Autumn Launch - Delivery Failed',
        subCriteria: [{ field: 'id', operation: 'HasFailedCampaignDelivery', value: 'camp-1' }]
      }
    ];

    for (const testCase of expectedCases) {
      openSpy.mockClear();
      component.openCreateSegmentDialog(testCase.preset);

      expect(openSpy).toHaveBeenCalledWith(SegmentFormDialogComponent, {
        width: '720px',
        data: {
          segment: null,
          initialName: testCase.name,
          initialCriteria: {
            segmentOperation: 'And',
            subCriteria: testCase.subCriteria
          }
        }
      });
    }

    expect(successSpy).toHaveBeenCalledWith('Segment "Autumn Launch - Opened" created successfully');
  });

  it('opens SegmentFormDialogComponent pre-filled for specific link clickers via openCreateLinkSegmentDialog', async () => {
    const fixture = TestBed.createComponent(CampaignAnalyticsComponent);
    fixture.detectChanges();

    flushInitialAnalyticsRequests(completedExecutiveSummary);
    fixture.detectChanges();
    await fixture.whenStable();

    const component = fixture.componentInstance;
    const dialog = fixture.debugElement.injector.get(MatDialog);
    const openSpy = vi.spyOn(dialog, 'open').mockReturnValue({
      afterClosed: () => of(undefined)
    } as MatDialogRef<SegmentFormDialogComponent>);

    component.openCreateLinkSegmentDialog({
      linkId: 'link-1',
      originalUrl: 'https://inboxhero.local/promo'
    });

    expect(openSpy).toHaveBeenCalledWith(SegmentFormDialogComponent, {
      width: '720px',
      data: {
        segment: null,
        initialName: 'Autumn Launch - Clicked inboxhero.local/promo',
        initialCriteria: {
          segmentOperation: 'And',
          subCriteria: [
            {
              field: 'id',
              operation: 'HasClickedSpecificLink',
              value: 'camp-1:link-1'
            }
          ]
        }
      }
    });
  });
});
