import { Component, OnInit, inject, signal, DestroyRef } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatCardModule } from '@angular/material/card';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { CampaignAnalyticsService, CampaignSummary, LinkSummary } from './analytics.service';
import { StatCardComponent } from '../../../shared/components/stat-card/stat-card.component';

@Component({
  selector: 'app-campaign-analytics',
  standalone: true,
  imports: [
    RouterLink,
    MatCardModule,
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    StatCardComponent
  ],
  templateUrl: './campaign-analytics.component.html',
  styleUrl: './campaign-analytics.component.scss'
})
export class CampaignAnalyticsComponent implements OnInit {
  private route = inject(ActivatedRoute);
  private analyticsService = inject(CampaignAnalyticsService);
  private destroyRef = inject(DestroyRef);

  campaignId = signal('');
  isLoading = signal(false);
  summary = signal<CampaignSummary | null>(null);
  links = signal<LinkSummary[]>([]);
  hasError = signal(false);

  linkColumns = ['originalUrl', 'totalClicks', 'uniqueClicks'];

  ngOnInit(): void {
    const id = this.route.snapshot.paramMap.get('id') ?? '';
    this.campaignId.set(id);
    if (!id) {
      this.hasError.set(true);
      return;
    }
    this.loadAnalytics(id);
  }

  loadAnalytics(campaignId: string): void {
    this.isLoading.set(true);
    this.hasError.set(false);

    forkJoin({
      summary: this.analyticsService.getCampaignSummary(campaignId).pipe(
        catchError(() => {
          this.hasError.set(true);
          return of(null);
        })
      ),
      links: this.analyticsService.getLinkSummaries(campaignId).pipe(
        catchError(() => {
          this.hasError.set(true);
          return of([] as LinkSummary[]);
        })
      )
    })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ summary, links }) => {
          this.summary.set(summary);
          this.links.set(links);
          this.isLoading.set(false);
        },
        error: () => {
          this.hasError.set(true);
          this.isLoading.set(false);
        }
      });
  }
}
