import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { of } from 'rxjs';
import { CampaignAnalyticsComponent } from './campaign-analytics.component';

describe('CampaignAnalyticsComponent', () => {
  let httpTesting: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [CampaignAnalyticsComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideNoopAnimations(),
        provideRouter([]),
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
  });

  afterEach(() => {
    httpTesting.verify();
  });

  it('loads campaign status, snapshot, template used, and recipient engagement', async () => {
    const fixture = TestBed.createComponent(CampaignAnalyticsComponent);
    fixture.detectChanges();

    httpTesting.expectOne('/campaigns/camp-1').flush({
      id: 'camp-1',
      tenantId: 'tenant-1',
      name: 'Autumn Launch',
      templateId: 'tmpl-1',
      segmentId: 'seg-1',
      fromName: 'InboxHero Team',
      fromEmail: 'hello@inboxhero.local',
      subject: 'Welcome to Autumn Launch',
      status: 'Completed',
      totalRecipients: 2,
      emailsSent: 2,
      emailsFailed: 0,
      createdAt: '2026-10-25T10:00:00Z',
      completedAt: '2026-10-25T10:05:00Z'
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
      htmlTemplate: '<html><head><style>body { color: #0f766e; }</style></head><body><h1>Hello VIP!</h1><script>alert(1)</script></body></html>',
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

    fixture.detectChanges();
    await fixture.whenStable();

    const component = fixture.componentInstance;
    expect(component.campaign()?.status).toBe('Completed');
    expect(component.segmentName()).toBe('VIP Customers');
    expect(component.template()?.name).toBe('Autumn Promo Template');
    expect(component.templateHtml()).toContain('Hello VIP!');
    expect(String(component.trustedTemplateHtml())).toContain('<style>body { color: #0f766e; }</style>');
    expect(String(component.trustedTemplateHtml())).not.toContain('<script>');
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
});
