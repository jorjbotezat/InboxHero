import { Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { SegmentsService, SegmentContact } from '../segments.service';
import { PaginatedResult } from '../../../core/models/paginated-result.model';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';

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
    PaginationComponent
  ],
  templateUrl: './segment-contacts.component.html',
  styleUrl: './segment-contacts.component.scss'
})
export class SegmentContactsComponent implements OnInit {
  private segmentsService = inject(SegmentsService);
  private route = inject(ActivatedRoute);

  private segmentId = '';

  contacts = signal<SegmentContact[]>([]);
  isLoading = signal(false);
  currentPage = signal(1);
  pageSize = signal(50);
  totalItems = signal(0);
  totalPages = signal(0);

  displayedColumns = ['email', 'firstName', 'lastName'];

  constructor() {
    this.route.paramMap.pipe(takeUntilDestroyed()).subscribe(params => {
      this.segmentId = params.get('id') ?? '';
    });
  }

  ngOnInit(): void {
    this.loadContacts();
  }

  loadContacts(): void {
    if (!this.segmentId) return;
    this.isLoading.set(true);
    this.segmentsService.getSegmentContacts(this.segmentId, this.currentPage(), this.pageSize()).subscribe({
      next: (result: PaginatedResult<SegmentContact>) => {
        this.contacts.set(result.items);
        this.totalItems.set(result.totalCount);
        this.totalPages.set(result.totalPages);
        this.isLoading.set(false);
      },
      error: () => this.isLoading.set(false)
    });
  }

  onPageChange(page: number): void {
    this.currentPage.set(page);
    this.loadContacts();
  }

  onPageSizeChange(size: number): void {
    this.pageSize.set(size);
  }
}
