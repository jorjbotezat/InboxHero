import { TestBed } from '@angular/core/testing';
import { HttpClientTestingModule, HttpTestingController } from '@angular/common/http/testing';
import { TeamService } from './team.service';
import { GetMembersResponse, UpdateMemberRolesResponse } from './models/team-member.model';

describe('TeamService', () => {
  let service: TeamService;
  let httpMock: HttpTestingController;

  const tenantId = '08fa3a83-ceec-411c-90f8-fff7b98f27af';

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [HttpClientTestingModule],
      providers: [TeamService]
    });

    service = TestBed.inject(TeamService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('should be created', () => {
    expect(service).toBeTruthy();
  });

  it('should fetch members and pending invitations via GET /tenant-management/tenants/{tenantId}/members', () => {
    const mockResponse: GetMembersResponse = {
      members: [
        {
          id: 'mem-1',
          tenantId,
          userId: 'user-1',
          userEmail: 'owner@example.com',
          roles: ['TenantOwner']
        }
      ],
      invitations: [
        {
          id: 'inv-1',
          tenantId,
          inviteeEmail: 'pending@example.com',
          roles: ['Analyst'],
          expiresAt: new Date().toISOString(),
          status: 'Pending'
        }
      ]
    };

    service.getMembers(tenantId).subscribe(res => {
      expect(res.members.length).toBe(1);
      expect(res.invitations.length).toBe(1);
      expect(res.members[0].userEmail).toBe('owner@example.com');
      expect(res.invitations[0].status).toBe('Pending');
    });

    const req = httpMock.expectOne(`/tenant-management/tenants/${tenantId}/members`);
    expect(req.request.method).toBe('GET');
    req.flush(mockResponse);
  });

  it('should invite a new member via POST /tenant-management/invitations and return invitationUrl', () => {
    const email = 'new@example.com';
    const roles = ['CampaignManager', 'TemplateDesigner'];
    const mockResponse = {
      id: 'inv-123',
      invitationUrl: 'http://localhost:4200/auth/accept-invitation?token=raw-token-123'
    };

    service.inviteMember(tenantId, email, roles).subscribe(url => {
      expect(url).toBe(mockResponse.invitationUrl);
    });

    const req = httpMock.expectOne('/tenant-management/invitations');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ inviteeEmail: email, roles });
    req.flush(mockResponse);
  });

  it('should update member roles via PUT /tenant-management/tenants/{tenantId}/members/{userId}/roles', () => {
    const userId = 'user-456';
    const roles = ['TenantOwner', 'Analyst'];
    const mockResponse: UpdateMemberRolesResponse = {
      tenantId,
      userId,
      roles
    };

    service.updateMemberRoles(tenantId, userId, roles).subscribe(res => {
      expect(res.roles).toEqual(roles);
    });

    const req = httpMock.expectOne(`/tenant-management/tenants/${tenantId}/members/${userId}/roles`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ roles });
    req.flush(mockResponse);
  });

  it('should remove member via DELETE /tenant-management/tenants/{tenantId}/members/{userId}', () => {
    const userId = 'user-456';

    service.removeMember(tenantId, userId).subscribe();

    const req = httpMock.expectOne(`/tenant-management/tenants/${tenantId}/members/${userId}`);
    expect(req.request.method).toBe('DELETE');
    req.flush(null);
  });

  it('should revoke invitation via POST /tenant-management/invitations/{invitationId}/revoke', () => {
    const invitationId = 'inv-999';

    service.revokeInvitation(tenantId, invitationId).subscribe();

    const req = httpMock.expectOne(`/tenant-management/invitations/${invitationId}/revoke`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({});
    req.flush(null);
  });
});
