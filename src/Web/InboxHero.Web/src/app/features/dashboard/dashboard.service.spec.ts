import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { DashboardService, DashboardStats } from './dashboard.service';

describe('DashboardService', () => {
  let service: DashboardService;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()]
    });

    service = TestBed.inject(DashboardService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('counts only Running campaigns as activeCampaigns', () => {
    let actual: DashboardStats | undefined;

    service.getStats().subscribe(stats => {
      actual = stats;
    });

    httpMock.expectOne('/contacts/stats').flush({
      totalCount: 150,
      growthPercentage: 12.5,
      lastUpdatedAt: '2026-01-01T00:00:00Z'
    });
    httpMock.expectOne('/campaigns?page=1&pageSize=100').flush({
      items: [
        { status: 'Running' },
        { status: 'Active' },
        { status: 'Draft' },
        { status: 'Running' },
        { status: 'Completed' }
      ],
      totalCount: 5
    });
    httpMock.expectOne('/segments?page=1&pageSize=1').flush({ items: [], totalCount: 8 });
    httpMock.expectOne('/templates?page=1&pageSize=1').flush({ items: [], totalCount: 14 });

    expect(actual).toEqual({
      totalContacts: 150,
      contactGrowthPercentage: 12.5,
      contactsLastUpdated: '2026-01-01T00:00:00Z',
      activeCampaigns: 2,
      totalSegments: 8,
      totalTemplates: 14
    });
  });

  it('falls back to zero counts when backend endpoints fail', () => {
    let actual: DashboardStats | undefined;

    service.getStats().subscribe(stats => {
      actual = stats;
    });

    httpMock.expectOne('/contacts/stats').flush('Error', { status: 500, statusText: 'Server Error' });
    httpMock.expectOne('/campaigns?page=1&pageSize=100').flush('Error', { status: 500, statusText: 'Server Error' });
    httpMock.expectOne('/segments?page=1&pageSize=1').flush('Error', { status: 500, statusText: 'Server Error' });
    httpMock.expectOne('/templates?page=1&pageSize=1').flush('Error', { status: 500, statusText: 'Server Error' });

    expect(actual?.totalContacts).toBe(0);
    expect(actual?.contactGrowthPercentage).toBe(0);
    expect(actual?.activeCampaigns).toBe(0);
    expect(actual?.totalSegments).toBe(0);
    expect(actual?.totalTemplates).toBe(0);
  });
});
