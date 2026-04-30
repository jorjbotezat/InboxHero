import { Component, OnInit, inject, signal, DestroyRef } from '@angular/core';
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
import { SegmentsService } from '../segments.service';
import { Segment, Criteria } from '../models/segment.model';
import { PaginatedResult } from '../../../core/models/paginated-result.model';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { SegmentFormDialogComponent } from '../form/segment-form-dialog.component';
import { NotificationService } from '../../../shared/services/notification.service';
import { AuthorizationService } from '../../../core/auth/authorization.service';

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
  styleUrl: './segment-list.component.scss'
})
export class SegmentListComponent implements OnInit {
  private segmentsService = inject(SegmentsService);
  private dialog = inject(MatDialog);
  private notifications = inject(NotificationService);
  private authz = inject(AuthorizationService);
  private destroyRef = inject(DestroyRef);

  segments = signal<Segment[]>([]);
  currentPage = signal(1);
  pageSize = signal(10);
  totalItems = signal(0);
  totalPages = signal(0);
  isLoading = signal(false);

  canManage = this.authz.canManageSegments;

  displayedColumns = ['name', 'criteria', 'contactCount', 'actions'];

  ngOnInit(): void {
    this.loadSegments();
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
      width: '600px',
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
      width: '600px',
      data: { segment }
    });

    dialogRef.afterClosed().subscribe(result => {
      if (result) {
        this.loadSegments();
        this.notifications.success('Segment updated successfully');
      }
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
      const parts = criteria.subCriteria.map(c => this.formatCriteriaPart(c));
      const combinator = criteria.segmentOperation || 'And';
      return parts.join(` ${combinator} `);
    }

    return this.formatCriteriaPart(criteria);
  }

  private formatCriteriaPart(criteria: Criteria): string {
    if (!criteria.field) return '';
    const operation = this.formatOperation(criteria.operation);
    return `${criteria.field} ${operation} "${criteria.value}"`;
  }

  private formatOperation(operation?: string): string {
    switch (operation) {
      case 'Equals': return 'is';
      case 'Contains': return 'contains';
      case 'StartsWith': return 'starts with';
      case 'EndsWith': return 'ends with';
      case 'GreaterThan': return '>';
      case 'LessThan': return '<';
      default: return 'is';
    }
  }
}
