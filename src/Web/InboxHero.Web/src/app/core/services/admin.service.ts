import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';

export interface TenantSummary {
  tenantId: string;
  name?: string;
  memberCount: number;
}

@Injectable({ providedIn: 'root' })
export class AdminService {
  private http = inject(HttpClient);

  getAllTenants(): Observable<TenantSummary[]> {
    return this.http.get<TenantSummary[]>('/tenant-management/admin/tenants');
  }
}
