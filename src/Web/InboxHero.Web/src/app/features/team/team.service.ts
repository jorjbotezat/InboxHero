import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import {
  AssignableTenantRole,
  InviteMemberRequest,
  TeamMember,
  UpdateMemberRolesRequest
} from './models/team-member.model';

@Injectable({
  providedIn: 'root'
})
export class TeamService {
  private http = inject(HttpClient);
  private readonly baseUrl = '/tenant-management';

  getMembers(tenantId: string): Observable<TeamMember[]> {
    return this.http.get<TeamMember[]>(`${this.baseUrl}/tenants/${tenantId}/members`);
  }

  inviteMember(tenantId: string, email: string, roles: AssignableTenantRole[]): Observable<string> {
    const request: InviteMemberRequest = {
      inviteeEmail: email,
      roles
    };
    return this.http.post<{ invitationUrl: string }>(`${this.baseUrl}/tenants/${tenantId}/invitations`, request)
      .pipe(map(response => response.invitationUrl));
  }

  removeMember(tenantId: string, userId: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/tenants/${tenantId}/members/${userId}`);
  }

  updateMemberRoles(
    tenantId: string,
    userId: string,
    roles: AssignableTenantRole[]
  ): Observable<void> {
    const request: UpdateMemberRolesRequest = { roles };
    return this.http.put<void>(
      `${this.baseUrl}/tenants/${tenantId}/members/${userId}/roles`,
      request
    );
  }
}
