import { TestBed } from '@angular/core/testing';
import { provideZonelessChangeDetection } from '@angular/core';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { JourneyBuilderComponent } from './journey-builder.component';
import { JourneysService } from '../journeys.service';
import { CampaignsService } from '../../campaigns/campaigns.service';
import { SegmentsService } from '../../segments/segments.service';
import { TemplatesService } from '../../templates/templates.service';
import { NotificationService } from '../../../shared/services/notification.service';

describe('JourneyBuilderComponent', () => {
  let journeysService: {
    getJourney: ReturnType<typeof vi.fn>;
    createJourney: ReturnType<typeof vi.fn>;
    updateJourneyDraft: ReturnType<typeof vi.fn>;
    publishJourney: ReturnType<typeof vi.fn>;
    pauseJourney: ReturnType<typeof vi.fn>;
    resumeJourney: ReturnType<typeof vi.fn>;
    streamMetrics: ReturnType<typeof vi.fn>;
  };
  let campaignsService: {
    getCampaigns: ReturnType<typeof vi.fn>;
    createCampaign: ReturnType<typeof vi.fn>;
  };

  beforeEach(async () => {
    journeysService = {
      getJourney: vi.fn().mockReturnValue(of({
        id: 'j-1',
        tenantId: 't-1',
        name: 'Welcome',
        status: 'Active',
        reEnrollmentPolicy: 'OnceEver',
        activeVersionNumber: 1,
        draftDefinition: {
          nodes: [{ id: 'trigger', type: 'Trigger', label: 'Entry', triggerType: 'ContactCreated' }]
        },
        createdAt: '2026-12-22T00:00:00Z'
      })),
      createJourney: vi.fn(),
      updateJourneyDraft: vi.fn(),
      publishJourney: vi.fn(),
      pauseJourney: vi.fn(),
      resumeJourney: vi.fn(),
      streamMetrics: vi.fn().mockReturnValue(of({
        journeyId: 'j-1',
        totalEnrolled: 12,
        activeCount: 5,
        waitingCount: 3,
        completedCount: 4,
        exitedCount: 0,
        failedCount: 0,
        nodes: [{ nodeId: 'trigger', entered: 12, waiting: 0, completed: 12, conditionTrue: 0, conditionFalse: 0, failed: 0 }],
        generatedAtUtc: '2026-12-22T00:00:00Z'
      }))
    };

    campaignsService = {
      getCampaigns: vi.fn().mockReturnValue(of({ items: [], page: 1, pageSize: 100, totalCount: 0, totalPages: 0 })),
      createCampaign: vi.fn().mockReturnValue(of({
        id: 'camp-inline-1',
        tenantId: 't-1',
        name: 'Welcome Step',
        templateId: 'tpl-1',
        kind: 'JourneyStep',
        journeyId: 'j-1',
        fromName: 'Acme',
        fromEmail: 'hi@acme.com',
        subject: 'Welcome!',
        status: 'Draft',
        totalRecipients: 0,
        emailsSent: 0,
        emailsFailed: 0,
        createdAt: '2026-12-22T00:00:00Z'
      }))
    };

    await TestBed.configureTestingModule({
      imports: [JourneyBuilderComponent],
      providers: [
        provideZonelessChangeDetection(),
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: { get: () => 'j-1' } } }
        },
        { provide: JourneysService, useValue: journeysService },
        { provide: CampaignsService, useValue: campaignsService },
        {
          provide: SegmentsService,
          useValue: { getSegments: vi.fn().mockReturnValue(of({ items: [], page: 1, pageSize: 100, totalCount: 0, totalPages: 0 })) }
        },
        {
          provide: TemplatesService,
          useValue: { getTemplates: vi.fn().mockReturnValue(of({ items: [], page: 1, pageSize: 100, totalCount: 0, totalPages: 0 })) }
        },
        {
          provide: NotificationService,
          useValue: { success: vi.fn(), info: vi.fn(), error: vi.fn() }
        }
      ]
    }).compileComponents();
  });

  it('loads journey, binds SSE node metrics, adds a SendEmail step, and creates an inline JourneyStep campaign', () => {
    const fixture = TestBed.createComponent(JourneyBuilderComponent);
    const component = fixture.componentInstance;
    fixture.detectChanges();

    expect(component.name()).toBe('Welcome');
    expect(component.nodeMetricsMap().get('trigger')?.entered).toBe(12);

    component.addNodeAtSlot('trigger', 'next', 'SendEmail');
    expect(component.nodes()).toHaveLength(2);
    expect(component.selectedNode()?.type).toBe('SendEmail');

    component.inlineEmailName.set('Welcome Step');
    component.inlineEmailTemplateId.set('tpl-1');
    component.inlineEmailSubject.set('Welcome!');
    component.inlineEmailFromName.set('Acme');
    component.inlineEmailFromEmail.set('hi@acme.com');
    component.createInlineJourneyEmail();

    expect(campaignsService.createCampaign).toHaveBeenCalledWith(
      expect.objectContaining({ kind: 'JourneyStep', journeyId: 'j-1', name: 'Welcome Step' })
    );
    expect(component.selectedNode()?.campaignId).toBe('camp-inline-1');
  });
});
