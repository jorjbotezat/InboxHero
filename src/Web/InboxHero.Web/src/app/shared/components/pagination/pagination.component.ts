import { Component, input, output, ChangeDetectionStrategy } from '@angular/core';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';

@Component({
  selector: 'app-pagination',
  standalone: true,
  imports: [MatPaginatorModule],
  templateUrl: './pagination.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './pagination.component.scss'
})
export class PaginationComponent {
  currentPage = input(1);
  totalPages = input(1);
  pageSize = input(10);
  totalItems = input(0);
  pageSizeOptions = input([10, 25, 50, 100]);

  pageChange = output<number>();
  pageSizeChange = output<number>();

  get pageIndex(): number {
    return this.currentPage() - 1;
  }

  onPageChange(event: PageEvent): void {
    if (event.pageSize !== this.pageSize()) {
      this.pageSizeChange.emit(event.pageSize);
      this.pageChange.emit(1);
    } else {
      this.pageChange.emit(event.pageIndex + 1);
    }
  }
}
