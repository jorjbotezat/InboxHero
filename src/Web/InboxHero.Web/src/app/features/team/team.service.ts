import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { TeamMember, InviteMemberRequest } from './models/team-member.model';

@Injectable({
  providedIn: 'root'
})
export class TeamService {
  private http = inject(HttpClient);
  private readonly baseUrl = '/tenant-management';

  getMembers(tenantId: string): Observable<TeamMember[]> {
    return this.http.get<TeamMember[]>(`${this.baseUrl}/tenants/${tenantId}/members`);
  }

  inviteMember(tenantId: string, email: string, roles: string[]): Observable<string> {
    const request: InviteMemberRequest = {
      inviteeEmail: email,
      roles
    };
    return this.http.post(`${this.baseUrl}/tenants/${tenantId}/invitations`, request, {
      responseType: 'text'
    });
  }

  removeMember(tenantId: string, memberId: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/tenants/${tenantId}/members/${memberId}`);
  }
}
