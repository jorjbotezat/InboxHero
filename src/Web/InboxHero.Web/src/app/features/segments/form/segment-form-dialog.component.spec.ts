import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { SegmentFormDialogComponent, SegmentFormDialogData } from './segment-form-dialog.component';
import { AuthService } from '../../../core/auth/auth.service';

describe('SegmentFormDialogComponent', () => {
  let httpTesting: HttpTestingController;
  let dialogRefSpy: jasmine.SpyObj<MatDialogRef<SegmentFormDialogComponent>>;

  function setup(data: SegmentFormDialogData) {
    dialogRefSpy = jasmine.createSpyObj('MatDialogRef', ['close']);

    TestBed.configureTestingModule({
      imports: [SegmentFormDialogComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideNoopAnimations(),
        { provide: MatDialogRef, useValue: dialogRefSpy },
        { provide: MAT_DIALOG_DATA, useValue: data },
        {
          provide: AuthService,
          useValue: {
            getAccessToken: () => 'test-token',
            currentTenantId: () => 'tenant-1'
          }
        }
      ]
    });

    httpTesting = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(SegmentFormDialogComponent);
    return { fixture, component: fixture.componentInstance };
  }

  afterEach(() => {
    httpTesting.verify();
  });

  function flushInitRequests(expectLinkCampaignId?: string): void {
    httpTesting.expectOne('/contacts/schema').flush({ fields: [] });
    httpTesting
      .expectOne(req => req.url === '/campaigns' && req.params.get('page') === '1' && req.params.get('pageSize') === '100')
      .flush({
        items: [
          {
            id: 'camp-1',
            tenantId: 'tenant-1',
            name: 'Autumn Launch',
            templateId: 'tmpl-1',
            segmentId: 'seg-1',
            fromName: 'Team',
            fromEmail: 'team@inboxhero.local',
            subject: 'Autumn',
            status: 'Completed',
            totalRecipients: 10,
            emailsSent: 10,
            emailsFailed: 0,
            createdAt: '2026-10-25T10:00:00Z'
          },
          {
            id: 'camp-draft',
            tenantId: 'tenant-1',
            name: 'Draft Campaign',
            templateId: 'tmpl-1',
            segmentId: 'seg-1',
            fromName: 'Team',
            fromEmail: 'team@inboxhero.local',
            subject: 'Draft',
            status: 'Draft',
            totalRecipients: 0,
            emailsSent: 0,
            emailsFailed: 0,
            createdAt: '2026-10-25T10:00:00Z'
          }
        ],
        page: 1,
        pageSize: 100,
        totalCount: 2,
        totalPages: 1,
        hasPreviousPage: false,
        hasNextPage: false
      });

    if (expectLinkCampaignId) {
      httpTesting.expectOne(`/analytics/campaigns/${expectLinkCampaignId}/links`).flush([
        {
          campaignId: expectLinkCampaignId,
          linkId: 'link-1',
          originalUrl: 'https://inboxhero.local/promo',
          totalClicks: 5,
          uniqueClicks: 4
        }
      ]);
    }
  }

  it('pre-populates name, engagement criteria, and loads campaign links for HasClickedSpecificLink', () => {
    const { fixture, component } = setup({
      segment: null,
      initialName: 'Autumn Launch - Clicked promo',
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
    });

    fixture.detectChanges();
    flushInitRequests('camp-1');
    fixture.detectChanges();

    expect(component.form.get('name')?.value).toBe('Autumn Launch - Clicked promo');
    expect(component.campaigns().map(c => c.id)).toEqual(['camp-1']);
    expect(component.getLinksForCampaign('camp-1').length).toBe(1);

    const row = component.criteriaArray.at(0);
    expect(row.get('field')?.value).toBe('campaignEngagement');
    expect(row.get('operation')?.value).toBe('HasClickedSpecificLink');
    expect(row.get('campaignId')?.value).toBe('camp-1');
    expect(row.get('linkId')?.value).toBe('link-1');
    expect(row.get('value')?.value).toBe('camp-1:link-1');

    component.onSubmit();

    const createReq = httpTesting.expectOne('/segments');
    expect(createReq.request.method).toBe('POST');
    expect(createReq.request.body).toEqual({
      name: 'Autumn Launch - Clicked promo',
      criteria: {
        segmentOperation: 'And',
        subCriteria: [
          {
            field: 'id',
            operation: 'HasClickedSpecificLink',
            value: 'camp-1:link-1'
          }
        ]
      }
    });
    createReq.flush({ id: 'seg-new', name: 'Autumn Launch - Clicked promo' });
    expect(dialogRefSpy.close).toHaveBeenCalledWith(jasmine.objectContaining({ id: 'seg-new' }));
  });

  it('syncs campaignId and resets linkId when switching to non-link engagement operation', () => {
    const { fixture, component } = setup({ segment: null });
    fixture.detectChanges();
    flushInitRequests();
    fixture.detectChanges();

    const row = component.criteriaArray.at(0);
    row.get('field')?.setValue('campaignEngagement');
    component.onFieldChange(0);

    expect(row.get('operation')?.value).toBe('HasOpenedCampaign');
    expect(row.get('value')?.value).toBe('');

    row.get('operation')?.setValue('HasClickedSpecificLink');
    component.onOperationChange(0);
    row.get('campaignId')?.setValue('camp-1');
    component.onEngagementTargetChange(0, true);

    httpTesting.expectOne('/analytics/campaigns/camp-1/links').flush([
      {
        campaignId: 'camp-1',
        linkId: 'link-1',
        originalUrl: 'https://inboxhero.local/promo',
        totalClicks: 5,
        uniqueClicks: 4
      }
    ]);

    expect(row.get('value')?.value).toBe('');
    row.get('linkId')?.setValue('link-1');
    component.onEngagementTargetChange(0);
    expect(row.get('value')?.value).toBe('camp-1:link-1');

    row.get('operation')?.setValue('HasFailedCampaignDelivery');
    component.onOperationChange(0);
    expect(row.get('linkId')?.value).toBe('');
    expect(row.get('value')?.value).toBe('camp-1');
  });
});
