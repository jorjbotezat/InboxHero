import { TestBed } from '@angular/core/testing';
import { provideHttpClient, withXhr } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { SegmentFormDialogComponent, SegmentFormDialogData } from './segment-form-dialog.component';
import { AuthService } from '../../../core/auth/auth.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { GenerateSegmentCriteriaResponse } from '../models/segment.model';

describe('SegmentFormDialogComponent', () => {
  let httpTesting: HttpTestingController;
  let dialogRefSpy: { close: ReturnType<typeof vi.fn> };
  let notificationsSpy: { success: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn> };

  function setup(data: SegmentFormDialogData) {
    dialogRefSpy = { close: vi.fn() };
    notificationsSpy = { success: vi.fn(), error: vi.fn() };

    TestBed.configureTestingModule({
      imports: [SegmentFormDialogComponent],
      providers: [
        provideHttpClient(withXhr()),
        provideHttpClientTesting(),
        { provide: MatDialogRef, useValue: dialogRefSpy },
        { provide: MAT_DIALOG_DATA, useValue: data },
        { provide: NotificationService, useValue: notificationsSpy },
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
    vi.useRealTimers();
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
    expect(dialogRefSpy.close).toHaveBeenCalledWith(expect.objectContaining({ id: 'seg-new' }));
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

  it('generates AI criteria, hydrates resolved campaigns/links/custom fields, populates nested Or group, and forwards sourcePrompt on submit', () => {
    const { fixture, component } = setup({ segment: null });
    fixture.detectChanges();
    flushInitRequests();
    fixture.detectChanges();

    const prompt = 'Contacts at Acme or Globex in Germany who clicked the pricing link';
    component.applyExamplePrompt(prompt);
    expect(component.aiPrompt()).toBe(prompt);

    component.generateWithAi();
    expect(component.isGeneratingAi()).toBe(true);

    const aiResponse: GenerateSegmentCriteriaResponse = {
      suggestedName: 'Acme/Globex Germany Pricing Clickers',
      explanation: 'Targets contacts at Acme or Globex in Germany who clicked the pricing link.',
      previewContactCount: 14,
      warnings: ['Matched "pricing link" to https://inboxhero.local/pricing.'],
      resolvedCampaigns: [
        {
          campaignId: 'camp-resolved',
          campaignName: 'Spring Promo',
          subject: 'Spring Deals',
          links: [{ linkId: 'link-pricing', originalUrl: 'https://inboxhero.local/pricing' }]
        }
      ],
      resolvedCustomFields: [
        {
          name: 'country',
          displayName: 'Country',
          type: 'String',
          fieldPath: 'customFields.string.country'
        }
      ],
      criteria: {
        segmentOperation: 'And',
        subCriteria: [
          {
            segmentOperation: 'Or',
            subCriteria: [
              { field: 'company', operation: 'Equals', value: 'Acme' },
              { field: 'company', operation: 'Equals', value: 'Globex' }
            ]
          },
          { field: 'customFields.string.country', operation: 'Equals', value: 'Germany' },
          { field: 'id', operation: 'HasClickedSpecificLink', value: 'camp-resolved:link-pricing' }
        ]
      }
    };

    const aiReq = httpTesting.expectOne('/segments/generate-criteria');
    expect(aiReq.request.method).toBe('POST');
    expect(aiReq.request.body).toEqual({ prompt });
    aiReq.flush(aiResponse);

    expect(component.isGeneratingAi()).toBe(false);
    expect(component.form.get('name')?.value).toBe('Acme/Globex Germany Pricing Clickers');
    expect(component.aiExplanation()).toBe(aiResponse.explanation);
    expect(component.aiWarnings()).toEqual(aiResponse.warnings);
    expect(component.previewCount()).toBe(14);
    expect(component.confirmedSourcePrompt()).toBe(prompt);
    expect(component.hasCampaignOption('camp-resolved')).toBe(true);
    expect(component.hasLinkOption('camp-resolved', 'link-pricing')).toBe(true);
    expect(component.fieldOptions().some(f => f.value === 'customFields.string.country')).toBe(true);
    expect(component.isGroupControl(component.criteriaArray.at(0))).toBe(true);
    expect(component.getGroupSubCriteria(0).length).toBe(2);

    component.onSubmit();

    const createReq = httpTesting.expectOne('/segments');
    expect(createReq.request.method).toBe('POST');
    expect(createReq.request.body).toEqual({
      name: 'Acme/Globex Germany Pricing Clickers',
      criteria: aiResponse.criteria,
      sourcePrompt: prompt
    });
    createReq.flush({ id: 'seg-ai', name: 'Acme/Globex Germany Pricing Clickers' });
    expect(dialogRefSpy.close).toHaveBeenCalledWith(expect.objectContaining({ id: 'seg-ai' }));
  });

  it('restores prior form snapshot and omits sourcePrompt on undoAiChanges()', () => {
    const { fixture, component } = setup({
      segment: null,
      initialName: 'Manual Draft',
      initialCriteria: {
        segmentOperation: 'And',
        subCriteria: [{ field: 'email', operation: 'Contains', value: '@manual.io' }]
      }
    });

    fixture.detectChanges();
    flushInitRequests();
    fixture.detectChanges();

    component.aiPrompt.set('Contacts at Acme');
    component.generateWithAi();

    httpTesting.expectOne('/segments/generate-criteria').flush({
      suggestedName: 'AI Suggested',
      explanation: 'AI explanation',
      previewContactCount: 8,
      resolvedCampaigns: [],
      resolvedCustomFields: [],
      warnings: [],
      criteria: {
        segmentOperation: 'And',
        subCriteria: [{ field: 'company', operation: 'Equals', value: 'Acme' }]
      }
    } satisfies GenerateSegmentCriteriaResponse);

    expect(component.form.get('name')?.value).toBe('Manual Draft');
    expect(component.criteriaArray.at(0).get('field')?.value).toBe('company');
    expect(component.confirmedSourcePrompt()).toBe('Contacts at Acme');

    component.undoAiChanges();

    expect(component.undoSnapshot()).toBeNull();
    expect(component.aiExplanation()).toBeNull();
    expect(component.confirmedSourcePrompt()).toBeNull();
    expect(component.criteriaArray.at(0).get('field')?.value).toBe('email');
    expect(component.criteriaArray.at(0).get('value')?.value).toBe('@manual.io');

    component.onSubmit();

    const createReq = httpTesting.expectOne('/segments');
    expect(createReq.request.body).toEqual({
      name: 'Manual Draft',
      criteria: {
        segmentOperation: 'And',
        subCriteria: [{ field: 'email', operation: 'Contains', value: '@manual.io' }]
      }
    });
    expect('sourcePrompt' in createReq.request.body).toBe(false);
    createReq.flush({ id: 'seg-restored', name: 'Manual Draft' });
  });

  it('sets aiError fallback banner and clears loading state on HTTP 503 without calling notifications.error', () => {
    const { fixture, component } = setup({ segment: null });
    fixture.detectChanges();
    flushInitRequests();
    fixture.detectChanges();

    component.aiPrompt.set('Contacts in Germany');
    component.generateWithAi();
    expect(component.isGeneratingAi()).toBe(true);

    httpTesting.expectOne('/segments/generate-criteria').flush(
      { title: 'Service Unavailable', detail: 'AI model quota exceeded.' },
      { status: 503, statusText: 'Service Unavailable' }
    );

    expect(component.isGeneratingAi()).toBe(false);
    expect(component.aiError()).toBe('AI model quota exceeded.');
    expect(notificationsSpy.error).not.toHaveBeenCalled();

    fixture.detectChanges();
    const alertBanner = (fixture.nativeElement as HTMLElement).querySelector('.ai-fallback-banner.is-failed');
    expect(alertBanner?.textContent).toContain('AI model quota exceeded.');
  });

  it('builds and serializes depth-2 nested condition groups accurately on submit', () => {
    const { fixture, component } = setup({ segment: null });
    fixture.detectChanges();
    flushInitRequests();
    fixture.detectChanges();

    component.form.get('name')?.setValue('Enterprise Segment');
    const firstLeaf = component.criteriaArray.at(0);
    firstLeaf.patchValue({ field: 'email', operation: 'Contains', value: '@enterprise.com' });

    component.addCriteriaGroup();
    expect(component.criteriaArray.length).toBe(2);
    expect(component.isGroupControl(component.criteriaArray.at(1))).toBe(true);

    const subArray = component.getGroupSubCriteria(1);
    expect(subArray.length).toBe(2);
    subArray.at(0).patchValue({ field: 'company', operation: 'Equals', value: 'Acme' });
    subArray.at(1).patchValue({ field: 'company', operation: 'Equals', value: 'Globex' });

    component.addSubCriteriaToGroup(1);
    expect(subArray.length).toBe(3);
    component.removeSubCriteriaFromGroup(1, 2);
    expect(subArray.length).toBe(2);

    component.onSubmit();

    const req = httpTesting.expectOne('/segments');
    expect(req.request.body).toEqual({
      name: 'Enterprise Segment',
      criteria: {
        segmentOperation: 'And',
        subCriteria: [
          { field: 'email', operation: 'Contains', value: '@enterprise.com' },
          {
            segmentOperation: 'Or',
            subCriteria: [
              { field: 'company', operation: 'Equals', value: 'Acme' },
              { field: 'company', operation: 'Equals', value: 'Globex' }
            ]
          }
        ]
      }
    });
    req.flush({ id: 'seg-nested', name: 'Enterprise Segment' });
  });

  it('debounces live preview count requests by 400ms when criteria changes', () => {
    const { fixture, component } = setup({ segment: null });
    fixture.detectChanges();
    flushInitRequests();
    fixture.detectChanges();

    vi.useFakeTimers();

    const row = component.criteriaArray.at(0);
    row.get('field')?.setValue('company');
    row.get('operation')?.setValue('Equals');
    row.get('value')?.setValue('Acme');

    vi.advanceTimersByTime(399);
    httpTesting.expectNone('/segments/preview');

    vi.advanceTimersByTime(1);
    const previewReq = httpTesting.expectOne('/segments/preview');
    expect(previewReq.request.method).toBe('POST');
    expect(previewReq.request.body).toEqual({
      criteria: {
        segmentOperation: 'And',
        subCriteria: [{ field: 'company', operation: 'Equals', value: 'Acme' }]
      }
    });
    previewReq.flush({ contactCount: 27 });

    expect(component.previewCount()).toBe(27);
    expect(component.isPreviewLoading()).toBe(false);
  });
});
