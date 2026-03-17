import { Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterLink } from '@angular/router';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatMenuModule } from '@angular/material/menu';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatDialog } from '@angular/material/dialog';
import { MatSnackBar } from '@angular/material/snack-bar';
import { CampaignsService } from '../campaigns.service';
import { Campaign, CampaignStatus } from '../models/campaign.model';
import { PaginatedResult } from '../../../core/models/paginated-result.model';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { CampaignFormDialogComponent } from '../form/campaign-form-dialog.component';

@Component({
  selector: 'app-campaign-list',
  standalone: true,
  imports: [
    CommonModule,
    RouterLink,
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MatMenuModule,
    MatTooltipModule,
    PaginationComponent
  ],
  templateUrl: './campaign-list.component.html',
  styleUrl: './campaign-list.component.scss'
})
export class CampaignListComponent implements OnInit {
  private campaignsService = inject(CampaignsService);
  private dialog = inject(MatDialog);
  private snackBar = inject(MatSnackBar);

  campaigns = signal<Campaign[]>([]);
  currentPage = signal(1);
  pageSize = signal(50);
  totalItems = signal(0);
  totalPages = signal(0);
  isLoading = signal(false);

  displayedColumns = ['name', 'status', 'recipients', 'stats', 'analytics', 'actions'];

  ngOnInit(): void {
    this.loadCampaigns();
  }

  loadCampaigns(): void {
    this.isLoading.set(true);
    this.campaignsService.getCampaigns(this.currentPage(), this.pageSize()).subscribe({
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
        this.snackBar.open('Campaign created successfully', 'Close', { duration: 3000 });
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
            this.snackBar.open('Campaign paused', 'Close', { duration: 3000 });
          },
          error: () => {
            this.snackBar.open('Failed to pause campaign', 'Close', { duration: 3000 });
          }
        });
      }
    });
  }

  resumeCampaign(campaign: Campaign): void {
    this.campaignsService.resumeCampaign(campaign.id).subscribe({
      next: () => {
        this.loadCampaigns();
        this.snackBar.open('Campaign resumed', 'Close', { duration: 3000 });
      },
      error: () => {
        this.snackBar.open('Failed to resume campaign', 'Close', { duration: 3000 });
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
            this.snackBar.open('Campaign cancelled', 'Close', { duration: 3000 });
          },
          error: () => {
            this.snackBar.open('Failed to cancel campaign', 'Close', { duration: 3000 });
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
