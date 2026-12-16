import { Component, OnInit, inject, signal, DestroyRef, ChangeDetectionStrategy } from '@angular/core';
import { DatePipe, NgClass } from '@angular/common';
import { Router } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatDialog } from '@angular/material/dialog';
import { MatTooltipModule } from '@angular/material/tooltip';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TemplatesService } from '../templates.service';
import { EmailTemplate } from '../models/template.model';
import { PaginatedResult } from '../../../core/models/paginated-result.model';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { TemplateFormDialogComponent } from '../form/template-form-dialog.component';
import { NotificationService } from '../../../shared/services/notification.service';
import { RuntimeConfigService } from '../../../core/config/runtime-config.service';
import { resolveTemplateImageUrl } from '../template-image-url.util';

@Component({
  selector: 'app-template-list',
  standalone: true,
  imports: [
    DatePipe,
    NgClass,
    MatButtonModule,
    MatIconModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    PaginationComponent
  ],
  templateUrl: './template-list.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './template-list.component.scss'
})
export class TemplateListComponent implements OnInit {
  private templatesService = inject(TemplatesService);
  private dialog = inject(MatDialog);
  private notifications = inject(NotificationService);
  private destroyRef = inject(DestroyRef);
  private router = inject(Router);
  private runtimeConfig = inject(RuntimeConfigService);

  templates = signal<EmailTemplate[]>([]);
  currentPage = signal(1);
  pageSize = signal(10);
  totalItems = signal(0);
  totalPages = signal(0);
  isLoading = signal(false);
  failedThumbnails = signal<Set<string>>(new Set());
  publishingTemplateId = signal<string | null>(null);

  ngOnInit(): void {
    this.loadTemplates();
  }

  loadTemplates(): void {
    this.isLoading.set(true);
    this.templatesService.getTemplates(this.currentPage(), this.pageSize())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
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
    this.currentPage.set(1);
    this.loadTemplates();
  }

  getThumbnailUrl(template: EmailTemplate): string | null {
    if (!template.thumbnailUrl || this.failedThumbnails().has(template.id)) {
      return null;
    }

    return resolveTemplateImageUrl(template.thumbnailUrl, this.runtimeConfig.apiUrl);
  }

  onThumbnailError(templateId: string): void {
    this.failedThumbnails.update(set => {
      const next = new Set(set);
      next.add(templateId);
      return next;
    });
  }

  navigateToCatalog(): void {
    this.router.navigate(['/templates/catalog']);
  }

  openCreateDialog(): void {
    const dialogRef = this.dialog.open(TemplateFormDialogComponent, {
      width: '500px',
      data: { template: null }
    });

    dialogRef.afterClosed().subscribe((result: EmailTemplate | boolean | undefined) => {
      if (result) {
        this.loadTemplates();
        this.notifications.success('Template created successfully');
        if (result !== true && typeof result === 'object') {
          const template = result as EmailTemplate;
          if (template.isVisualTemplate) {
            this.router.navigate(['/templates', template.id, 'editor']);
          } else {
            this.router.navigate(['/templates', template.id, 'content']);
          }
        }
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
        this.notifications.success('Template updated successfully');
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
            this.notifications.success('Template deleted successfully');
          },
          error: () => {}
        });
      }
    });
  }

  getStatusClass(template: EmailTemplate): string {
    return template.isDraft ? 'status-draft' : 'status-published';
  }

  getStatusText(template: EmailTemplate): string {
    return template.isDraft ? 'Draft' : 'Published';
  }

  editContent(template: EmailTemplate): void {
    if (template.isVisualTemplate) {
      this.router.navigate(['/templates', template.id, 'editor']);
    } else {
      this.router.navigate(['/templates', template.id, 'content']);
    }
  }

  publishTemplate(template: EmailTemplate, event?: Event): void {
    event?.stopPropagation();

    if (this.publishingTemplateId()) return;

    if (!template.hasContent) {
      const dialogRef = this.dialog.open(ConfirmDialogComponent, {
        width: '440px',
        data: {
          title: 'Publish Template Without Content?',
          message: `"${template.name}" does not have email content yet. You can still publish it, but campaigns will send an empty template until content is added. Proceed?`,
          confirmText: 'Publish Anyway',
          confirmColor: 'primary'
        } as ConfirmDialogData
      });

      dialogRef.afterClosed().subscribe(confirmed => {
        if (confirmed) {
          this.executePublish(template);
        }
      });
      return;
    }

    this.executePublish(template);
  }

  private executePublish(template: EmailTemplate): void {
    this.publishingTemplateId.set(template.id);
    this.templatesService.publishTemplate(template.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.publishingTemplateId.set(null);
          this.templates.update(list =>
            list.map(t => (t.id === template.id ? { ...t, isDraft: false, publishedAt: new Date().toISOString() } : t))
          );
          this.notifications.success(`Template "${template.name}" published! It is now available for campaigns.`);
        },
        error: () => {
          this.publishingTemplateId.set(null);
          this.notifications.error('Failed to publish template');
        }
      });
  }

  unpublishTemplate(template: EmailTemplate, event?: Event): void {
    event?.stopPropagation();

    if (this.publishingTemplateId()) return;

    const dialogRef = this.dialog.open(ConfirmDialogComponent, {
      width: '440px',
      data: {
        title: 'Revert Template to Draft?',
        message: `Are you sure you want to revert "${template.name}" to draft? It will no longer appear as an option for new campaigns until published again.`,
        confirmText: 'Revert to Draft',
        confirmColor: 'warn'
      } as ConfirmDialogData
    });

    dialogRef.afterClosed().subscribe(confirmed => {
      if (confirmed) {
        this.publishingTemplateId.set(template.id);
        this.templatesService.unpublishTemplate(template.id)
          .pipe(takeUntilDestroyed(this.destroyRef))
          .subscribe({
            next: () => {
              this.publishingTemplateId.set(null);
              this.templates.update(list =>
                list.map(t => (t.id === template.id ? { ...t, isDraft: true, publishedAt: undefined } : t))
              );
              this.notifications.info(`Template "${template.name}" reverted to draft.`);
            },
            error: () => {
              this.publishingTemplateId.set(null);
              this.notifications.error('Failed to unpublish template');
            }
          });
      }
    });
  }

  togglePublish(template: EmailTemplate, event?: Event): void {
    if (template.isDraft) {
      this.publishTemplate(template, event);
    } else {
      this.unpublishTemplate(template, event);
    }
  }
}
