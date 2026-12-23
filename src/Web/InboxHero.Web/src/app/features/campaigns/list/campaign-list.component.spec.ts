import { TestBed } from '@angular/core/testing';
import { provideZonelessChangeDetection } from '@angular/core';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { CampaignListComponent } from './campaign-list.component';
import { CampaignsService } from '../campaigns.service';
import { CampaignAnalyticsService } from '../analytics/analytics.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { Campaign } from '../models/campaign.model';

describe('CampaignListComponent', () => {
  let campaignsService: { getCampaigns: ReturnType<typeof vi.fn> };

  beforeEach(async () => {
    campaignsService = {
      getCampaigns: vi.fn().mockReturnValue(of({
        items: [],
        page: 1,
        pageSize: 10,
        totalCount: 0,
        totalPages: 0
      }))
    };

    await TestBed.configureTestingModule({
      imports: [CampaignListComponent],
      providers: [
        provideZonelessChangeDetection(),
        provideRouter([]),
        { provide: CampaignsService, useValue: campaignsService },
        {
          provide: CampaignAnalyticsService,
          useValue: { streamTenantCampaignMetrics: vi.fn().mockReturnValue(of()) }
        },
        {
          provide: NotificationService,
          useValue: { success: vi.fn(), info: vi.fn(), error: vi.fn() }
        }
      ]
    }).compileComponents();
  });

  it('defaults to Broadcast filter and reloads when switching to JourneyStep or All', () => {
    const fixture = TestBed.createComponent(CampaignListComponent);
    const component = fixture.componentInstance;
    fixture.detectChanges();

    expect(campaignsService.getCampaigns).toHaveBeenCalledWith(1, 10, 'Broadcast');

    component.onKindChange('JourneyStep');
    expect(campaignsService.getCampaigns).toHaveBeenCalledWith(1, 10, 'JourneyStep');

    component.onKindChange('All');
    expect(campaignsService.getCampaigns).toHaveBeenCalledWith(1, 10, undefined);
  });

  it('disables broadcast mutations for JourneyStep campaigns', () => {
    const fixture = TestBed.createComponent(CampaignListComponent);
    const component = fixture.componentInstance;
    const journeyStepCampaign: Campaign = {
      id: 'c-1',
      tenantId: 't-1',
      name: 'Step 1',
      templateId: 'tpl-1',
      kind: 'JourneyStep',
      journeyId: 'j-1',
      fromName: 'Acme',
      fromEmail: 'hi@acme.com',
      subject: 'Hi',
      status: 'Draft',
      totalRecipients: 0,
      emailsSent: 0,
      emailsFailed: 0,
      createdAt: '2026-12-22T00:00:00Z'
    };

    expect(component.canSchedule(journeyStepCampaign)).toBe(false);
    expect(component.canPause({ ...journeyStepCampaign, status: 'Running' })).toBe(false);
    expect(component.canResume({ ...journeyStepCampaign, status: 'Paused' })).toBe(false);
    expect(component.canCancel({ ...journeyStepCampaign, status: 'Running' })).toBe(false);
  });
});
