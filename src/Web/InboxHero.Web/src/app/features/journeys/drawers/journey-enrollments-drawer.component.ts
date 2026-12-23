import { Component, DestroyRef, OnChanges, inject, input, output, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatDialog } from '@angular/material/dialog';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { JourneysService } from '../journeys.service';
import { JourneyEnrollmentItem, JourneyEnrollmentStatus } from '../models/journey.model';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { NotificationService } from '../../../shared/services/notification.service';
import { loadPaginatedIntoSignals } from '../../../shared/utils/pagination.util';

@Component({
  selector: 'app-journey-enrollments-drawer',
  standalone: true,
  imports: [DatePipe, MatButtonModule, MatIconModule, MatProgressSpinnerModule],
  templateUrl: './journey-enrollments-drawer.component.html',
  styleUrl: './journey-enrollments-drawer.component.scss'
})
export class JourneyEnrollmentsDrawerComponent implements OnChanges {
  private readonly journeysService = inject(JourneysService);
  private readonly dialog = inject(MatDialog);
  private readonly notifications = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  readonly journeyId = input.required<string>();
  readonly filterNodeId = input<string | null>(null);
  readonly closed = output<void>();

  readonly enrollments = signal<JourneyEnrollmentItem[]>([]);
  readonly totalItems = signal(0);
  readonly totalPages = signal(0);
  readonly isLoading = signal(false);
  readonly statusFilter = signal<JourneyEnrollmentStatus | undefined>(undefined);

  ngOnChanges(): void {
    this.loadEnrollments();
  }

  loadEnrollments(): void {
    const id = this.journeyId();
    if (!id) {
      return;
    }

    loadPaginatedIntoSignals(
      this.journeysService.listEnrollments(id, 1, 25, this.statusFilter(), this.filterNodeId() ?? undefined),
      this.destroyRef,
      {
        items: this.enrollments,
        totalItems: this.totalItems,
        totalPages: this.totalPages,
        isLoading: this.isLoading
      }
    );
  }

  removeEnrollment(item: JourneyEnrollmentItem): void {
    const dialogRef = this.dialog.open(ConfirmDialogComponent, {
      width: '440px',
      data: {
        title: 'Remove Contact from Journey',
        message: `Remove contact ${item.contactId} from this journey?`,
        confirmText: 'Remove',
        confirmColor: 'warn'
      } as ConfirmDialogData
    });

    dialogRef.afterClosed().pipe(takeUntilDestroyed(this.destroyRef)).subscribe(confirmed => {
      if (!confirmed) {
        return;
      }

      this.journeysService.exitEnrollment(this.journeyId(), item.id)
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe({
          next: () => {
            this.notifications.success('Contact removed from journey');
            this.loadEnrollments();
          },
          error: () => {}
        });
    });
  }

  isActiveStatus(status: JourneyEnrollmentStatus): boolean {
    return (
      status === 'Active' ||
      status === 'Waiting' ||
      status === 'AwaitingEmailDispatch' ||
      status === 'Processing'
    );
  }
}
