import { Component, OnInit, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { MatTableModule } from '@angular/material/table';
import { MatCardModule } from '@angular/material/card';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { CampaignAnalyticsService, CampaignSummary, LinkSummary } from './analytics.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { StatCardComponent } from '../../../shared/components/stat-card/stat-card.component';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';

@Component({
  selector: 'app-campaign-analytics',
  standalone: true,
  imports: [
    RouterLink,
    MatTableModule,
    MatCardModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    StatCardComponent,
    PaginationComponent,
  ],
  templateUrl: './campaign-analytics.component.html',
  styleUrl: './campaign-analytics.component.scss',
})
export class CampaignAnalyticsComponent implements OnInit {
  private route = inject(ActivatedRoute);
  private analyticsService = inject(CampaignAnalyticsService);
  private notifications = inject(NotificationService);
  private destroyRef = inject(DestroyRef);

  readonly campaignId = this.route.snapshot.paramMap.get('id') ?? '';

  isLoading = signal(false);
  summary = signal<CampaignSummary | null>(null);
  links = signal<LinkSummary[]>([]);
  totalLinks = signal(0);

  currentPage = signal(1);
  pageSize = signal(10);
  totalPages = signal(0);

  displayedColumns = ['linkId', 'totalClicks', 'uniqueClicks'];

  ngOnInit(): void {
    this.loadData();
  }

  loadData(): void {
    if (!this.campaignId) return;

    this.isLoading.set(true);

    forkJoin({
      summary: this.analyticsService.getCampaignSummary(this.campaignId),
      links: this.analyticsService.getLinkSummaries(this.campaignId, this.currentPage(), this.pageSize()),
    })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ summary, links }) => {
          this.summary.set(summary);
          this.links.set(links);
          // Estimate total pages: if full page returned, at least one more page may exist
          const estimatedTotal = links.length < this.pageSize()
            ? (this.currentPage() - 1) * this.pageSize() + links.length
            : this.currentPage() * this.pageSize() + 1;
          this.totalLinks.set(estimatedTotal);
          this.totalPages.set(Math.ceil(estimatedTotal / this.pageSize()));
          this.isLoading.set(false);
        },
        error: () => {
          this.notifications.error('Failed to load campaign analytics');
          this.isLoading.set(false);
        },
      });
  }

  loadLinks(): void {
    if (!this.campaignId) return;

    this.analyticsService
      .getLinkSummaries(this.campaignId, this.currentPage(), this.pageSize())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: links => {
          this.links.set(links);
          const estimatedTotal = links.length < this.pageSize()
            ? (this.currentPage() - 1) * this.pageSize() + links.length
            : this.currentPage() * this.pageSize() + 1;
          this.totalLinks.set(estimatedTotal);
          this.totalPages.set(Math.ceil(estimatedTotal / this.pageSize()));
        },
        error: () => {
          this.notifications.error('Failed to load link summaries');
        },
      });
  }

  onPageChange(page: number): void {
    this.currentPage.set(page);
    this.loadLinks();
  }

  onPageSizeChange(size: number): void {
    this.pageSize.set(size);
    this.currentPage.set(1);
    this.loadLinks();
  }
}
