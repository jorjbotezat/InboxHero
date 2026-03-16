import { Component, OnInit, inject, signal, DestroyRef } from '@angular/core';
import { NgClass, DecimalPipe } from '@angular/common';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatMenuModule } from '@angular/material/menu';
import { MatDialog } from '@angular/material/dialog';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CampaignsService } from '../campaigns.service';
import { Campaign, CampaignStatus } from '../models/campaign.model';
import { PaginatedResult } from '../../../core/models/paginated-result.model';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { CampaignFormDialogComponent } from '../form/campaign-form-dialog.component';
import { NotificationService } from '../../../shared/services/notification.service';

@Component({
  selector: 'app-campaign-list',
  standalone: true,
  imports: [
    NgClass,
    DecimalPipe,
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MatMenuModule,
    PaginationComponent
  ],
  templateUrl: './campaign-list.component.html',
  styleUrl: './campaign-list.component.scss'
})
export class CampaignListComponent implements OnInit {
  private campaignsService = inject(CampaignsService);
  private dialog = inject(MatDialog);
  private notifications = inject(NotificationService);
  private destroyRef = inject(DestroyRef);

  campaigns = signal<Campaign[]>([]);
  currentPage = signal(1);
  pageSize = signal(50);
  totalItems = signal(0);
  totalPages = signal(0);
  isLoading = signal(false);

  displayedColumns = ['name', 'status', 'recipients', 'stats', 'actions'];

  ngOnInit(): void {
    this.loadCampaigns();
  }

  loadCampaigns(): void {
    this.isLoading.set(true);
    this.campaignsService.getCampaigns(this.currentPage(), this.pageSize())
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

  onPageChange(page: number): void {
    this.currentPage.set(page);
    this.loadCampaigns();
  }

  onPageSizeChange(size: number): void {
    this.pageSize.set(size);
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

  pauseCampaign(campaign: Campaign): void {
    const dialogRef = this.dialog.open(ConfirmDialogComponent, {
      width: '400px',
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
          error: () => {
            this.notifications.error('Failed to pause campaign');
          }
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
      error: () => {
        this.notifications.error('Failed to resume campaign');
      }
    });
  }

  cancelCampaign(campaign: Campaign): void {
    const dialogRef = this.dialog.open(ConfirmDialogComponent, {
      width: '400px',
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
          error: () => {
            this.notifications.error('Failed to cancel campaign');
          }
        });
      }
    });
  }

  getStatusClass(status: CampaignStatus): string {
    return `status-${status.toLowerCase()}`;
  }

  canPause(campaign: Campaign): boolean {
    return campaign.status === 'Running';
  }

  canResume(campaign: Campaign): boolean {
    return campaign.status === 'Paused';
  }

  canCancel(campaign: Campaign): boolean {
    return campaign.status === 'Running' || campaign.status === 'Paused' || campaign.status === 'Scheduled';
  }
}
