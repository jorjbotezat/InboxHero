import { Component, OnInit, DestroyRef, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ActivatedRoute } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatTableModule } from '@angular/material/table';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatCardModule } from '@angular/material/card';
import { SegmentsService, SegmentContact } from '../segments.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';

@Component({
  selector: 'app-segment-contacts',
  standalone: true,
  imports: [
    RouterLink,
    MatTableModule,
    MatProgressSpinnerModule,
    MatButtonModule,
    MatIconModule,
    MatCardModule,
    PaginationComponent
  ],
  templateUrl: './segment-contacts.component.html',
  styleUrl: './segment-contacts.component.scss'
})
export class SegmentContactsComponent implements OnInit {
  private route = inject(ActivatedRoute);
  private segmentsService = inject(SegmentsService);
  private notifications = inject(NotificationService);
  private destroyRef = inject(DestroyRef);

  segmentId = this.route.snapshot.paramMap.get('id') ?? '';

  contacts = signal<SegmentContact[]>([]);
  isLoading = signal(false);
  currentPage = signal(1);
  pageSize = signal(10);
  totalItems = signal(0);
  totalPages = signal(0);

  displayedColumns = ['email', 'firstName', 'lastName'];

  ngOnInit(): void {
    this.loadContacts();
  }

  private loadContacts(): void {
    if (!this.segmentId) return;

    this.isLoading.set(true);
    this.segmentsService
      .getSegmentContacts(this.segmentId, this.currentPage(), this.pageSize())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: result => {
          this.contacts.set(result.items);
          this.totalItems.set(result.totalCount);
          this.totalPages.set(result.totalPages);
          this.isLoading.set(false);
        },
        error: () => {
          this.notifications.error('Failed to load segment contacts');
          this.isLoading.set(false);
        }
      });
  }

  onPageChange(page: number): void {
    this.currentPage.set(page);
    this.loadContacts();
  }

  onPageSizeChange(size: number): void {
    this.pageSize.set(size);
    this.currentPage.set(1);
    this.loadContacts();
  }
}
