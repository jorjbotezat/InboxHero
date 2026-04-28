import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';

export interface InvitationPreview {
  tenantId: string;
  tenantName: string;
  inviteeEmail: string;
  roles: string[];
  expiresAt: string;
  requiresPasswordSetup: boolean;
}

interface AcceptInvitationRequest {
  token?: string;
  completionToken?: string;
}

@Injectable({
  providedIn: 'root'
})
export class AcceptInvitationService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/tenant-management';

  getPreview(token?: string, completionToken?: string): Observable<InvitationPreview> {
    let params = new HttpParams();

    if (token) {
      params = params.set('token', token);
    }

    if (completionToken) {
      params = params.set('completionToken', completionToken);
    }

    return this.http.get<InvitationPreview>(`${this.baseUrl}/invitations/preview`, { params });
  }

  acceptInvitation(token?: string, completionToken?: string): Observable<void> {
    const request: AcceptInvitationRequest = {};

    if (token) {
      request.token = token;
    }

    if (completionToken) {
      request.completionToken = completionToken;
    }

    return this.http.post<void>(`${this.baseUrl}/invitations/accept`, request);
  }

  startHostedPasswordSetup(token: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/invitations/start-hosted-password-setup`, { token });
  }
}
