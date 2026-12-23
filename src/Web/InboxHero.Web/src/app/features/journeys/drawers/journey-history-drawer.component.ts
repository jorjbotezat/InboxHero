import { Component, DestroyRef, OnChanges, inject, input, output, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { JourneysService } from '../journeys.service';
import { JourneyHistoryItem } from '../models/journey.model';

@Component({
  selector: 'app-journey-history-drawer',
  standalone: true,
  imports: [DatePipe, MatButtonModule, MatIconModule, MatProgressSpinnerModule],
  templateUrl: './journey-history-drawer.component.html',
  styleUrl: './journey-history-drawer.component.scss'
})
export class JourneyHistoryDrawerComponent implements OnChanges {
  private readonly journeysService = inject(JourneysService);
  private readonly destroyRef = inject(DestroyRef);

  readonly journeyId = input.required<string>();
  readonly closed = output<void>();

  readonly entries = signal<JourneyHistoryItem[]>([]);
  readonly isLoading = signal(false);

  ngOnChanges(): void {
    const id = this.journeyId();
    if (!id) {
      return;
    }

    this.isLoading.set(true);
    this.journeysService.getHistory(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: items => {
          this.entries.set(items);
          this.isLoading.set(false);
        },
        error: () => {
          this.isLoading.set(false);
        }
      });
  }
}
