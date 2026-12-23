import { Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatIconModule } from '@angular/material/icon';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatDialog } from '@angular/material/dialog';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { JourneysService } from '../journeys.service';
import { JourneyListItem, JourneyStatus, JourneyTriggerType } from '../models/journey.model';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { NotificationService } from '../../../shared/services/notification.service';
import { loadPaginatedIntoSignals } from '../../../shared/utils/pagination.util';

@Component({
  selector: 'app-journey-list',
  standalone: true,
  imports: [
    DatePipe,
    DecimalPipe,
    RouterLink,
    MatTableModule,
    MatButtonModule,
    MatButtonToggleModule,
    MatIconModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    PaginationComponent
  ],
  templateUrl: './journey-list.component.html',
  styleUrl: './journey-list.component.scss'
})
export class JourneyListComponent implements OnInit {
  private readonly journeysService = inject(JourneysService);
  private readonly router = inject(Router);
  private readonly dialog = inject(MatDialog);
  private readonly notifications = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  readonly journeys = signal<JourneyListItem[]>([]);
  readonly selectedStatus = signal<JourneyStatus | 'All'>('All');
  readonly currentPage = signal(1);
  readonly pageSize = signal(10);
  readonly totalItems = signal(0);
  readonly totalPages = signal(0);
  readonly isLoading = signal(false);

  readonly displayedColumns = ['name', 'status', 'trigger', 'metrics', 'updated', 'actions'];

  ngOnInit(): void {
    this.loadJourneys();
  }

  loadJourneys(): void {
    const status = this.selectedStatus() === 'All' ? undefined : (this.selectedStatus() as JourneyStatus);
    loadPaginatedIntoSignals(
      this.journeysService.listJourneys(this.currentPage(), this.pageSize(), status),
      this.destroyRef,
      {
        items: this.journeys,
        totalItems: this.totalItems,
        totalPages: this.totalPages,
        isLoading: this.isLoading
      }
    );
  }

  onStatusFilterChange(status: JourneyStatus | 'All'): void {
    this.selectedStatus.set(status);
    this.currentPage.set(1);
    this.loadJourneys();
  }

  onPageChange(page: number): void {
    this.currentPage.set(page);
    this.loadJourneys();
  }

  onPageSizeChange(size: number): void {
    this.pageSize.set(size);
    this.currentPage.set(1);
    this.loadJourneys();
  }

  createNew(): void {
    void this.router.navigate(['/journeys', 'new']);
  }

  pauseJourney(journey: JourneyListItem): void {
    this.journeysService.pauseJourney(journey.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.notifications.success(`Journey "${journey.name}" paused`);
          this.loadJourneys();
        },
        error: () => {}
      });
  }

  resumeJourney(journey: JourneyListItem): void {
    this.journeysService.resumeJourney(journey.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.notifications.success(`Journey "${journey.name}" resumed`);
          this.loadJourneys();
        },
        error: () => {}
      });
  }

  stopJourney(journey: JourneyListItem): void {
    const dialogRef = this.dialog.open(ConfirmDialogComponent, {
      width: '480px',
      data: {
        title: 'Stop Journey',
        message: `Stop "${journey.name}" and exit all active contacts? This cannot be undone.`,
        confirmText: 'Stop Journey',
        confirmColor: 'warn'
      } as ConfirmDialogData
    });

    dialogRef.afterClosed().pipe(takeUntilDestroyed(this.destroyRef)).subscribe(confirmed => {
      if (!confirmed) {
        return;
      }

      this.journeysService.stopJourney(journey.id)
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe({
          next: () => {
            this.notifications.success(`Journey "${journey.name}" stopped`);
            this.loadJourneys();
          },
          error: () => {}
        });
    });
  }

  formatTrigger(trigger?: JourneyTriggerType | null): string {
    switch (trigger) {
      case 'SegmentMatched':
        return 'Segment Matched';
      case 'CampaignCompleted':
        return 'Campaign Completed';
      case 'ContactCreated':
        return 'Contact Created';
      default:
        return 'Unconfigured';
    }
  }
}
