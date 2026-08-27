import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { AcceptInvitationRequest } from './models/invitation.model';

@Injectable({ providedIn: 'root' })
export class InvitationService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/tenant-management/invitations';

  acceptInvitation(token: string): Observable<void> {
    const request: AcceptInvitationRequest = { token };
    return this.http.post<void>(`${this.baseUrl}/accept`, request);
  }
}
