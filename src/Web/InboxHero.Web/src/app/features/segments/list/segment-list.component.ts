import { Component, OnInit, inject, signal, DestroyRef, ChangeDetectionStrategy } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatCardModule } from '@angular/material/card';
import { MatChipsModule } from '@angular/material/chips';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatDialog } from '@angular/material/dialog';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { SegmentsService } from '../segments.service';
import { Segment, Criteria, isEngagementOperation, normalizeGuidD } from '../models/segment.model';
import { CampaignsService } from '../../campaigns/campaigns.service';
import { PaginatedResult } from '../../../core/models/paginated-result.model';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { SegmentFormDialogComponent } from '../form/segment-form-dialog.component';
import { NotificationService } from '../../../shared/services/notification.service';
import { ExportRunnerService } from '../../../shared/exports/export-runner.service';

@Component({
  selector: 'app-segment-list',
  standalone: true,
  imports: [
    RouterLink,
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatCardModule,
    MatChipsModule,
    MatTooltipModule,
    MatProgressSpinnerModule,
    PaginationComponent
  ],
  templateUrl: './segment-list.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './segment-list.component.scss'
})
export class SegmentListComponent implements OnInit {
  private segmentsService = inject(SegmentsService);
  private campaignsService = inject(CampaignsService, { optional: true });
  private dialog = inject(MatDialog);
  private notifications = inject(NotificationService);
  private exportRunner = inject(ExportRunnerService);
  private destroyRef = inject(DestroyRef);

  segments = signal<Segment[]>([]);
  campaignNamesMap = signal<Record<string, string>>({});
  currentPage = signal(1);
  pageSize = signal(10);
  totalItems = signal(0);
  totalPages = signal(0);
  isLoading = signal(false);

  displayedColumns = ['name', 'criteria', 'contactCount', 'actions'];

  ngOnInit(): void {
    this.loadSegments();
    this.loadCampaignNames();
  }

  private loadCampaignNames(): void {
    this.campaignsService
      ?.getCampaigns(1, 100)
      .pipe(
        catchError(() => of(null)),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe(result => {
        if (!result?.items) return;
        const map: Record<string, string> = {};
        for (const c of result.items) {
          map[normalizeGuidD(c.id).toLowerCase()] = c.name;
        }
        this.campaignNamesMap.set(map);
      });
  }

  loadSegments(): void {
    this.isLoading.set(true);
    this.segmentsService.getSegments(this.currentPage(), this.pageSize())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result: PaginatedResult<Segment>) => {
          this.segments.set(result.items);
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
    this.loadSegments();
  }

  onPageSizeChange(size: number): void {
    this.pageSize.set(size);
  }

  openCreateDialog(): void {
    const dialogRef = this.dialog.open(SegmentFormDialogComponent, {
      width: '840px',
      maxWidth: '95vw',
      data: { segment: null }
    });

    dialogRef.afterClosed().subscribe(result => {
      if (result) {
        this.loadSegments();
        this.notifications.success('Segment created successfully');
      }
    });
  }

  openEditDialog(segment: Segment): void {
    const dialogRef = this.dialog.open(SegmentFormDialogComponent, {
      width: '840px',
      maxWidth: '95vw',
      data: { segment }
    });

    dialogRef.afterClosed().subscribe(result => {
      if (result) {
        this.loadSegments();
        this.notifications.success('Segment updated successfully');
      }
    });
  }

  exportSegmentCsv(segment: Segment): void {
    this.exportRunner.startExport({
      startUrl: `/api/segments/${segment.id}/export/csv`,
      streamUrlForJob: jobId => `/api/segments/exports/${jobId}/stream`,
      title: `Export "${segment.name}" (CSV)`
    });
  }

  openDeleteDialog(segment: Segment): void {
    const dialogRef = this.dialog.open(ConfirmDialogComponent, {
      width: '400px',
      data: {
        title: 'Delete Segment',
        message: `Are you sure you want to delete "${segment.name}"? This action cannot be undone.`,
        confirmText: 'Delete',
        confirmColor: 'warn'
      } as ConfirmDialogData
    });

    dialogRef.afterClosed().subscribe(confirmed => {
      if (confirmed) {
        this.segmentsService.deleteSegment(segment.id).subscribe({
          next: () => {
            this.loadSegments();
            this.notifications.success('Segment deleted successfully');
          },
          error: () => {}
        });
      }
    });
  }

  formatCriteria(criteria: Criteria): string {
    if (!criteria) return 'No criteria defined';

    if (criteria.subCriteria && criteria.subCriteria.length > 0) {
      const parts = criteria.subCriteria.map(c => this.formatCriteriaPart(c)).filter(Boolean);
      if (parts.length === 0) return 'No criteria defined';
      const combinator = criteria.segmentOperation || 'And';
      return parts.join(` ${combinator} `);
    }

    return this.formatCriteriaPart(criteria) || 'No criteria defined';
  }

  private formatCriteriaPart(criteria: Criteria): string {
    if (criteria.subCriteria && criteria.subCriteria.length > 0) {
      const subParts = criteria.subCriteria.map(c => this.formatCriteriaPart(c)).filter(Boolean);
      if (subParts.length === 0) return '';
      const subCombinator = criteria.segmentOperation || 'And';
      return `(${subParts.join(` ${subCombinator} `)})`;
    }
    if (!criteria.field && !isEngagementOperation(criteria.operation)) return '';
    const isEngagement = isEngagementOperation(criteria.operation);
    const fieldName = isEngagement
      ? 'Campaign engagement'
      : (criteria.field ?? '').replace(/^customFields\.(string|number|date|boolean)\./, '');
    const operation = this.formatOperation(criteria.operation);
    const displayValue = isEngagement
      ? this.formatEngagementTarget(criteria.value)
      : (criteria.value ?? '');
    return `${fieldName} ${operation} "${displayValue}"`;
  }

  private formatEngagementTarget(rawValue?: string): string {
    if (!rawValue) return '';
    const [rawCampaignId, rawLinkId] = rawValue.split(':', 2);
    const campaignKey = normalizeGuidD(rawCampaignId).toLowerCase();
    const campaignName = this.campaignNamesMap()[campaignKey] ?? rawCampaignId;
    return rawLinkId ? `${campaignName} (specific link)` : campaignName;
  }

  private formatOperation(operation?: string): string {
    switch (operation) {
      case 'Equals': return 'is';
      case 'NotEquals': return 'is not';
      case 'Contains': return 'contains';
      case 'GreaterThan': return '>';
      case 'LessThan': return '<';
      case 'HasOpenedCampaign': return 'opened campaign';
      case 'HasNotOpenedCampaign': return 'did not open campaign';
      case 'HasClickedLink': return 'clicked any link in campaign';
      case 'HasNotClickedLink': return 'did not click any link in campaign';
      case 'HasClickedSpecificLink': return 'clicked specific link in campaign';
      case 'HasNotClickedSpecificLink': return 'did not click specific link in campaign';
      case 'HasFailedCampaignDelivery': return 'failed delivery in campaign';
      default: return 'is';
    }
  }
}
