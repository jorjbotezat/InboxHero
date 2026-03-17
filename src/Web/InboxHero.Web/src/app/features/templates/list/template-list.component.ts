import { Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterLink } from '@angular/router';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatDialog } from '@angular/material/dialog';
import { MatSnackBar } from '@angular/material/snack-bar';
import { TemplatesService } from '../templates.service';
import { EmailTemplate } from '../models/template.model';
import { PaginatedResult } from '../../../core/models/paginated-result.model';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { TemplateFormDialogComponent } from '../form/template-form-dialog.component';

@Component({
  selector: 'app-template-list',
  standalone: true,
  imports: [
    CommonModule,
    RouterLink,
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatCardModule,
    MatProgressSpinnerModule,
    PaginationComponent
  ],
  templateUrl: './template-list.component.html',
  styleUrl: './template-list.component.scss'
})
export class TemplateListComponent implements OnInit {
  private templatesService = inject(TemplatesService);
  private dialog = inject(MatDialog);
  private snackBar = inject(MatSnackBar);

  templates = signal<EmailTemplate[]>([]);
  currentPage = signal(1);
  pageSize = signal(50);
  totalItems = signal(0);
  totalPages = signal(0);
  isLoading = signal(false);

  displayedColumns = ['name', 'subject', 'status', 'lastModified', 'actions'];

  ngOnInit(): void {
    this.loadTemplates();
  }

  loadTemplates(): void {
    this.isLoading.set(true);
    this.templatesService.getTemplates(this.currentPage(), this.pageSize()).subscribe({
      next: (result: PaginatedResult<EmailTemplate>) => {
        this.templates.set(result.items);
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
    this.loadTemplates();
  }

  onPageSizeChange(size: number): void {
    this.pageSize.set(size);
  }

  openCreateDialog(): void {
    const dialogRef = this.dialog.open(TemplateFormDialogComponent, {
      width: '500px',
      data: { template: null }
    });

    dialogRef.afterClosed().subscribe(result => {
      if (result) {
        this.loadTemplates();
        this.snackBar.open('Template created successfully', 'Close', { duration: 3000 });
      }
    });
  }

  openEditDialog(template: EmailTemplate): void {
    const dialogRef = this.dialog.open(TemplateFormDialogComponent, {
      width: '500px',
      data: { template }
    });

    dialogRef.afterClosed().subscribe(result => {
      if (result) {
        this.loadTemplates();
        this.snackBar.open('Template updated successfully', 'Close', { duration: 3000 });
      }
    });
  }

  openDeleteDialog(template: EmailTemplate): void {
    const dialogRef = this.dialog.open(ConfirmDialogComponent, {
      width: '400px',
      data: {
        title: 'Delete Template',
        message: `Are you sure you want to delete "${template.name}"? This action cannot be undone.`,
        confirmText: 'Delete',
        confirmColor: 'warn'
      } as ConfirmDialogData
    });

    dialogRef.afterClosed().subscribe(confirmed => {
      if (confirmed) {
        this.templatesService.deleteTemplate(template.id).subscribe({
          next: () => {
            this.loadTemplates();
            this.snackBar.open('Template deleted successfully', 'Close', { duration: 3000 });
          },
          error: () => {
            this.snackBar.open('Failed to delete template', 'Close', { duration: 3000 });
          }
        });
      }
    });
  }

  getStatusClass(template: EmailTemplate): string {
    return template.isDraft ? 'status-draft' : 'status-active';
  }

  getStatusText(template: EmailTemplate): string {
    return template.isDraft ? 'Draft' : 'Published';
  }
}
