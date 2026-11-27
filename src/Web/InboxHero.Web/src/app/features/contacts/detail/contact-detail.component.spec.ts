import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { BehaviorSubject, of } from 'rxjs';
import { ContactDetailComponent } from './contact-detail.component';
import { AuthService } from '../../../core/auth/auth.service';

describe('ContactDetailComponent', () => {
  let httpTesting: HttpTestingController;
  let queryParamMap$: BehaviorSubject<ReturnType<typeof convertToParamMap>>;

  beforeEach(async () => {
    queryParamMap$ = new BehaviorSubject(convertToParamMap({}));

    await TestBed.configureTestingModule({
      imports: [ContactDetailComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideNoopAnimations(),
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
            paramMap: of(convertToParamMap({ id: 'contact-1' })),
            queryParamMap: queryParamMap$.asObservable(),
            snapshot: {
              paramMap: convertToParamMap({ id: 'contact-1' }),
              queryParamMap: convertToParamMap({})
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

  it('loads contact campaign list with campaignId and open status, then loads snapshot only when a campaign is selected', async () => {
    const fixture = TestBed.createComponent(ContactDetailComponent);
    fixture.detectChanges();

    httpTesting.expectOne('/contacts/contact-1').flush({
      id: 'contact-1',
      tenantId: 'tenant-1',
      email: 'alice@example.com',
      firstName: 'Alice',
      lastName: 'Smith',
      company: 'Acme Inc',
      jobTitle: 'VP Marketing',
      customFields: { subscription_tier: 'Enterprise' },
      createdAt: '2026-10-01T10:00:00Z'
    });

    httpTesting.expectOne('/analytics/contacts/contact-1/campaigns').flush([
      {
        campaignId: 'camp-1',
        deliveryStatus: 'Sent',
        sentAt: '2026-10-25T09:00:00Z',
        campaignCreatedAt: '2026-10-25T09:00:00Z',
        hasOpened: true,
        openCount: 2,
        firstOpenedAt: '2026-10-25T09:05:00Z',
        lastOpenedAt: '2026-10-25T09:30:00Z',
        openTimestamps: ['2026-10-25T09:05:00Z', '2026-10-25T09:30:00Z'],
        hasClicked: true,
        totalClicks: 1,
        lastClickedAt: '2026-10-25T09:06:00Z',
        clickedLinks: [
          {
            linkId: 'link-1',
            url: 'https://inboxhero.local/changelog',
            clickCount: 1,
            firstClickedAt: '2026-10-25T09:06:00Z',
            lastClickedAt: '2026-10-25T09:06:00Z',
            clickTimestamps: ['2026-10-25T09:06:00Z']
          }
        ]
      }
    ]);

    fixture.detectChanges();
    await fixture.whenStable();

    const component = fixture.componentInstance;
    expect(component.contact()?.email).toBe('alice@example.com');
    expect(component.campaigns().length).toBe(1);
    expect(component.openedCampaignsCount()).toBe(1);
    expect(component.clickedCampaignsCount()).toBe(1);
    expect(component.selectedCampaignId()).toBeNull();
    httpTesting.expectNone('/analytics/campaigns/camp-1/snapshot');

    component.toggleCampaignSelection('camp-1');
    expect(component.selectedCampaignId()).toBe('camp-1');

    httpTesting.expectOne('/analytics/campaigns/camp-1/snapshot').flush({
      campaignId: 'camp-1',
      tenantId: 'tenant-1',
      campaignName: 'October Product Update',
      fromName: 'InboxHero',
      fromEmail: 'news@inboxhero.local',
      subject: 'New Features in October',
      segmentId: 'seg-1',
      segmentName: 'Enterprise Users',
      templateId: 'tmpl-1',
      htmlTemplate: '<html><body>Update</body></html>',
      recipientCount: 10,
      createdAt: '2026-10-25T09:00:00Z'
    });

    fixture.detectChanges();
    await fixture.whenStable();

    const text = fixture.nativeElement.textContent;
    expect(text).toContain('October Product Update');
    expect(text).toContain('New Features in October');
    expect(text).toContain('https://inboxhero.local/changelog');
  });

  it('navigates back to campaign, segment, or contacts list based on returnUrl', () => {
    const router = TestBed.inject(Router);
    vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
    vi.spyOn(router, 'navigate').mockResolvedValue(true);

    const fixture = TestBed.createComponent(ContactDetailComponent);
    fixture.detectChanges();

    httpTesting.expectOne('/contacts/contact-1').flush({
      id: 'contact-1',
      tenantId: 'tenant-1',
      email: 'alice@example.com',
      createdAt: '2026-10-01T10:00:00Z'
    });
    httpTesting.expectOne('/analytics/contacts/contact-1/campaigns').flush([]);

    const component = fixture.componentInstance;

    // Default: back to /contacts
    component.goBack();
    expect(router.navigate).toHaveBeenCalledWith(['/contacts']);

    // From campaign
    queryParamMap$.next(convertToParamMap({ returnUrl: '/campaigns/camp-1/analytics' }));
    expect(component.backTooltip()).toBe('Back to Campaign');
    component.goBack();
    expect(router.navigateByUrl).toHaveBeenCalledWith('/campaigns/camp-1/analytics');

    // From segment
    queryParamMap$.next(convertToParamMap({ returnUrl: '/segments/seg-1/contacts' }));
    expect(component.backTooltip()).toBe('Back to Segment');
    component.goBack();
    expect(router.navigateByUrl).toHaveBeenCalledWith('/segments/seg-1/contacts');
  });
});
