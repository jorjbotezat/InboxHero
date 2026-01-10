import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, forkJoin, map, catchError, of } from 'rxjs';
import { PaginatedResult } from '../../core/models/paginated-result.model';

export interface ContactStats {
  totalCount: number;
  growthPercentage: number;
  lastUpdatedAt: string;
}

export interface DashboardStats {
  totalContacts: number;
  contactGrowthPercentage: number;
  contactsLastUpdated: string;
  activeCampaigns: number;
  totalSegments: number;
  totalTemplates: number;
}

@Injectable({
  providedIn: 'root'
})
export class DashboardService {
  private http = inject(HttpClient);

  getStats(): Observable<DashboardStats> {
    return forkJoin({
      contactStats: this.http.get<ContactStats>('/contacts/stats').pipe(
        catchError(() => of({ totalCount: 0, growthPercentage: 0, lastUpdatedAt: new Date().toISOString() }))
      ),
      campaigns: this.http.get<PaginatedResult<{ status: string }>>('/campaigns?page=1&pageSize=100').pipe(
        map(result => result.items.filter(c => c.status === 'Running' || c.status === 'Active').length),
        catchError(() => of(0))
      ),
      segments: this.http.get<PaginatedResult<unknown>>('/segments?page=1&pageSize=1').pipe(
        map(result => result.totalCount),
        catchError(() => of(0))
      ),
      templates: this.http.get<PaginatedResult<unknown>>('/templates?page=1&pageSize=1').pipe(
        map(result => result.totalCount),
        catchError(() => of(0))
      )
    }).pipe(
      map(results => ({
        totalContacts: results.contactStats.totalCount,
        contactGrowthPercentage: results.contactStats.growthPercentage,
        contactsLastUpdated: results.contactStats.lastUpdatedAt,
        activeCampaigns: results.campaigns,
        totalSegments: results.segments,
        totalTemplates: results.templates
      }))
    );
  }
}
