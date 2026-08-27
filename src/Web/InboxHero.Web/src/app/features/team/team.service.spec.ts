import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { TeamService } from './team.service';

describe('TeamService', () => {
  let service: TeamService;
  let httpTesting: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()]
    });
    service = TestBed.inject(TeamService);
    httpTesting = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpTesting.verify());

  it('updates a member with the requested tenant roles', () => {
    service.updateMemberRoles('tenant-1', 'user-1', ['Analyst', 'CampaignManager']).subscribe();

    const request = httpTesting.expectOne(
      '/tenant-management/tenants/tenant-1/members/user-1/roles'
    );
    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toEqual({ roles: ['Analyst', 'CampaignManager'] });
    request.flush(null);
  });
});
