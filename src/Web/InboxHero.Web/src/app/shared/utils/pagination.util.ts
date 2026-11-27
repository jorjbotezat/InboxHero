import { DestroyRef, WritableSignal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Observable } from 'rxjs';
import { PaginatedResult } from '../../core/models/paginated-result.model';

export interface PaginatedSignals<T> {
  items: WritableSignal<T[]>;
  totalItems: WritableSignal<number>;
  totalPages: WritableSignal<number>;
  isLoading: WritableSignal<boolean>;
}

export function loadPaginatedIntoSignals<T>(
  source$: Observable<PaginatedResult<T>>,
  destroyRef: DestroyRef,
  targets: PaginatedSignals<T>
): void {
  targets.isLoading.set(true);
  source$.pipe(takeUntilDestroyed(destroyRef)).subscribe({
    next: result => {
      targets.items.set(result.items);
      targets.totalItems.set(result.totalCount);
      targets.totalPages.set(result.totalPages);
      targets.isLoading.set(false);
    },
    error: () => {
      targets.isLoading.set(false);
    }
  });
}
