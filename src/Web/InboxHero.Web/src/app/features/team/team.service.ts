import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import {
  TeamMember,
  GetMembersResponse,
  InviteMemberRequest,
  UpdateMemberRolesRequest,
  UpdateMemberRolesResponse
} from './models/team-member.model';

@Injectable({
  providedIn: 'root'
})
export class TeamService {
  private http = inject(HttpClient);
  private readonly baseUrl = '/tenant-management';

  getMembers(tenantId: string): Observable<GetMembersResponse> {
    return this.http.get<GetMembersResponse>(`${this.baseUrl}/tenants/${tenantId}/members`);
  }

  inviteMember(tenantId: string, email: string, roles: string[]): Observable<string> {
    const request: InviteMemberRequest = {
      inviteeEmail: email,
      roles
    };
    return this.http.post<{ id: string; invitationUrl: string }>(`${this.baseUrl}/invitations`, request)
      .pipe(map(response => response.invitationUrl));
  }

  updateMemberRoles(tenantId: string, userId: string, roles: string[]): Observable<UpdateMemberRolesResponse> {
    const request: UpdateMemberRolesRequest = { roles };
    return this.http.put<UpdateMemberRolesResponse>(
      `${this.baseUrl}/tenants/${tenantId}/members/${userId}/roles`,
      request
    );
  }

  removeMember(tenantId: string, userId: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/tenants/${tenantId}/members/${userId}`);
  }

  revokeInvitation(tenantId: string, invitationId: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/invitations/${invitationId}/revoke`, {});
  }
}
