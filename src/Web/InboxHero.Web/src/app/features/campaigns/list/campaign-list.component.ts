import { Component, OnInit, inject, signal, DestroyRef, ChangeDetectionStrategy } from '@angular/core';
import { NgClass, DecimalPipe, DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatIconModule } from '@angular/material/icon';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatMenuModule } from '@angular/material/menu';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatDialog } from '@angular/material/dialog';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CampaignsService } from '../campaigns.service';
import { CampaignAnalyticsService } from '../analytics/analytics.service';
import { Campaign, CampaignKind, CampaignStatus } from '../models/campaign.model';
import { PaginatedResult } from '../../../core/models/paginated-result.model';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { CampaignFormDialogComponent } from '../form/campaign-form-dialog.component';
import { ScheduleCampaignDialogComponent, ScheduleCampaignDialogData } from '../schedule/schedule-campaign-dialog.component';
import { NotificationService } from '../../../shared/services/notification.service';

@Component({
  selector: 'app-campaign-list',
  standalone: true,
  imports: [
    NgClass,
    DecimalPipe,
    DatePipe,
    RouterLink,
    MatTableModule,
    MatButtonModule,
    MatButtonToggleModule,
    MatIconModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MatMenuModule,
    MatTooltipModule,
    PaginationComponent
  ],
  templateUrl: './campaign-list.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './campaign-list.component.scss'
})
export class CampaignListComponent implements OnInit {
  private readonly campaignsService = inject(CampaignsService);
  private readonly analyticsService = inject(CampaignAnalyticsService);
  private readonly dialog = inject(MatDialog);
  private readonly notifications = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  campaigns = signal<Campaign[]>([]);
  selectedKind = signal<CampaignKind | 'All'>('Broadcast');
  currentPage = signal(1);
  pageSize = signal(10);
  totalItems = signal(0);
  totalPages = signal(0);
  isLoading = signal(false);

  displayedColumns = ['name', 'status', 'recipients', 'stats', 'analytics', 'actions'];

  ngOnInit(): void {
    this.loadCampaigns();
    this.subscribeToLiveUpdates();
  }

  private subscribeToLiveUpdates(): void {
    this.analyticsService
      .streamTenantCampaignMetrics()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: update => {
          this.campaigns.update(current =>
            current.map(c => {
              if (c.id.toLowerCase() === update.campaignId.toLowerCase()) {
                return {
                  ...c,
                  emailsSent: update.emailsSent,
                  emailsFailed: update.emailsFailed,
                  status: update.isCompleted ? 'Completed' : c.status
                };
              }
              return c;
            })
          );
        },
        error: err => {
          console.warn('Real-time tenant campaign stream error:', err);
        }
      });
  }

  loadCampaigns(): void {
    this.isLoading.set(true);
    const kind = this.selectedKind() === 'All' ? undefined : (this.selectedKind() as CampaignKind);
    this.campaignsService.getCampaigns(this.currentPage(), this.pageSize(), kind)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result: PaginatedResult<Campaign>) => {
          this.campaigns.set(result.items);
          this.totalItems.set(result.totalCount);
          this.totalPages.set(result.totalPages);
          this.isLoading.set(false);
        },
        error: () => {
          this.isLoading.set(false);
        }
      });
  }

  onKindChange(kind: CampaignKind | 'All'): void {
    this.selectedKind.set(kind);
    this.currentPage.set(1);
    this.loadCampaigns();
  }

  onPageChange(page: number): void {
    this.currentPage.set(page);
    this.loadCampaigns();
  }

  onPageSizeChange(size: number): void {
    this.pageSize.set(size);
    this.currentPage.set(1);
    this.loadCampaigns();
  }

  openCreateDialog(): void {
    const dialogRef = this.dialog.open(CampaignFormDialogComponent, {
      width: '600px',
      data: { campaign: null }
    });

    dialogRef.afterClosed().subscribe(result => {
      if (result) {
        this.loadCampaigns();
        this.notifications.success('Campaign created successfully');
      }
    });
  }

  scheduleCampaign(campaign: Campaign): void {
    const dialogRef = this.dialog.open(ScheduleCampaignDialogComponent, {
      width: '500px',
      maxWidth: '95vw',
      data: { campaignName: campaign.name } as ScheduleCampaignDialogData
    });

    dialogRef.afterClosed().subscribe((scheduledAt: string | undefined) => {
      if (scheduledAt) {
        this.campaignsService.scheduleCampaign(campaign.id, { scheduledAt }).subscribe({
          next: () => {
            this.loadCampaigns();
            this.notifications.success('Campaign scheduled successfully');
          },
          error: () => {}
        });
      }
    });
  }

  pauseCampaign(campaign: Campaign): void {
    const dialogRef = this.dialog.open(ConfirmDialogComponent, {
      width: '500px',
      maxWidth: '95vw',
      data: {
        title: 'Pause Campaign',
        message: `Are you sure you want to pause "${campaign.name}"?`,
        confirmText: 'Pause',
        confirmColor: 'warn'
      } as ConfirmDialogData
    });

    dialogRef.afterClosed().subscribe(confirmed => {
      if (confirmed) {
        this.campaignsService.pauseCampaign(campaign.id).subscribe({
          next: () => {
            this.loadCampaigns();
            this.notifications.success('Campaign paused');
          },
          error: () => {}
        });
      }
    });
  }

  resumeCampaign(campaign: Campaign): void {
    this.campaignsService.resumeCampaign(campaign.id).subscribe({
      next: () => {
        this.loadCampaigns();
        this.notifications.success('Campaign resumed');
      },
      error: () => {}
    });
  }

  cancelCampaign(campaign: Campaign): void {
    const dialogRef = this.dialog.open(ConfirmDialogComponent, {
      width: '500px',
      maxWidth: '95vw',
      data: {
        title: 'Cancel Campaign',
        message: `Are you sure you want to cancel "${campaign.name}"? This action cannot be undone.`,
        confirmText: 'Cancel Campaign',
        confirmColor: 'warn'
      } as ConfirmDialogData
    });

    dialogRef.afterClosed().subscribe(confirmed => {
      if (confirmed) {
        this.campaignsService.cancelCampaign(campaign.id).subscribe({
          next: () => {
            this.loadCampaigns();
            this.notifications.success('Campaign cancelled');
          },
          error: () => {}
        });
      }
    });
  }

  getStatusClass(status: CampaignStatus): string {
    return `status-${status.toLowerCase()}`;
  }

  canSchedule(campaign: Campaign): boolean {
    return campaign.kind !== 'JourneyStep' && campaign.status === 'Draft';
  }

  canPause(campaign: Campaign): boolean {
    return campaign.kind !== 'JourneyStep' && campaign.status === 'Running';
  }

  canResume(campaign: Campaign): boolean {
    return campaign.kind !== 'JourneyStep' && campaign.status === 'Paused';
  }

  canCancel(campaign: Campaign): boolean {
    return (
      campaign.kind !== 'JourneyStep' &&
      (campaign.status === 'Running' || campaign.status === 'Paused' || campaign.status === 'Scheduled')
    );
  }
}
