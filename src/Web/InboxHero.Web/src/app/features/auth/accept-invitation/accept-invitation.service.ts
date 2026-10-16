import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import {
  InvitationPreviewResponse,
  StartHostedPasswordSetupResponse,
  AcceptInvitationRequest,
  AcceptInvitationResponse
} from './models/invitation.model';

@Injectable({
  providedIn: 'root'
})
export class AcceptInvitationService {
  private http = inject(HttpClient);
  private readonly baseUrl = '/tenant-management/invitations';

  getPreview(token: string): Observable<InvitationPreviewResponse> {
    const params = new HttpParams().set('token', token);
    return this.http.get<InvitationPreviewResponse>(`${this.baseUrl}/preview`, { params });
  }

  startHostedPasswordSetup(token: string): Observable<StartHostedPasswordSetupResponse> {
    return this.http.post<StartHostedPasswordSetupResponse>(`${this.baseUrl}/start-hosted-password-setup`, {
      token
    });
  }

  acceptInvitation(request: AcceptInvitationRequest): Observable<AcceptInvitationResponse> {
    return this.http.post<AcceptInvitationResponse>(`${this.baseUrl}/accept`, request);
  }
}
