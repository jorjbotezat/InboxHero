import { Component, OnInit, inject, signal, DestroyRef, ChangeDetectionStrategy } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { SegmentsService, SegmentContact } from '../segments.service';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';
import { loadPaginatedIntoSignals } from '../../../shared/utils/pagination.util';
import { ExportRunnerService } from '../../../shared/exports/export-runner.service';

@Component({
  selector: 'app-segment-contacts',
  standalone: true,
  imports: [
    RouterLink,
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    PaginationComponent
  ],
  templateUrl: './segment-contacts.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './segment-contacts.component.scss'
})
export class SegmentContactsComponent implements OnInit {
  private segmentsService = inject(SegmentsService);
  private exportRunner = inject(ExportRunnerService);
  private route = inject(ActivatedRoute);
  private destroyRef = inject(DestroyRef);

  segmentId = signal<string>('');
  contacts = signal<SegmentContact[]>([]);
  currentPage = signal(1);
  pageSize = signal(10);
  totalItems = signal(0);
  totalPages = signal(0);
  isLoading = signal(false);

  displayedColumns = ['email', 'firstName', 'lastName', 'company', 'phoneNumber', 'actions'];

  ngOnInit(): void {
    this.route.paramMap
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(params => {
        const id = params.get('id') ?? '';
        this.segmentId.set(id);
        this.currentPage.set(1);
        this.loadContacts();
      });
  }

  loadContacts(): void {
    const id = this.segmentId();
    if (!id) return;

    loadPaginatedIntoSignals(
      this.segmentsService.getSegmentContacts(id, this.currentPage(), this.pageSize()),
      this.destroyRef,
      {
        items: this.contacts,
        totalItems: this.totalItems,
        totalPages: this.totalPages,
        isLoading: this.isLoading
      }
    );
  }

  onPageChange(page: number): void {
    this.currentPage.set(page);
    this.loadContacts();
  }

  onPageSizeChange(size: number): void {
    this.pageSize.set(size);
  }

  exportSegmentCsv(): void {
    const id = this.segmentId();
    if (!id) return;

    this.exportRunner.startExport({
      startUrl: `/api/segments/${id}/export/csv`,
      streamUrlForJob: jobId => `/api/segments/exports/${jobId}/stream`,
      title: 'Export Segment Contacts (CSV)'
    });
  }
}
