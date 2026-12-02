import { Component, OnInit, TemplateRef, ViewChild, inject, signal, computed, DestroyRef, ChangeDetectionStrategy } from '@angular/core';
import { DatePipe, NgClass } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatCardModule } from '@angular/material/card';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatChipsModule } from '@angular/material/chips';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { CatalogService } from '../catalog.service';
import { TemplatesService } from '../templates.service';
import { CatalogTemplate } from '../models/template.model';
import { AuthService } from '../../../core/auth/auth.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { CatalogTemplateFormDialogComponent } from '../catalog-form/catalog-template-form-dialog.component';

@Component({
  selector: 'app-template-catalog',
  standalone: true,
  imports: [
    RouterLink,
    MatCardModule,
    MatButtonModule,
    MatIconModule,
    MatChipsModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    MatDialogModule,
    PaginationComponent
  ],
  templateUrl: './template-catalog.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './template-catalog.component.scss'
})
export class TemplateCatalogComponent implements OnInit {
  @ViewChild('previewDialog') previewDialogTemplate!: TemplateRef<any>;

  private readonly catalogService = inject(CatalogService);
  private readonly templatesService = inject(TemplatesService);
  private readonly authService = inject(AuthService);
  private readonly notifications = inject(NotificationService);
  readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  readonly isPlatformAdmin = computed(() => this.authService.hasRole('PlatformAdmin'));

  readonly templates = signal<CatalogTemplate[]>([]);
  readonly isLoading = signal(false);
  readonly cloningTemplateId = signal<string | null>(null);

  readonly currentPage = signal(1);
  readonly pageSize = signal(12);
  readonly totalItems = signal(0);
  readonly totalPages = signal(0);

  readonly categories = ['All', 'Onboarding', 'Product', 'Newsletter', 'Promotional', 'Events'];
  readonly selectedCategory = signal<string>('All');

  readonly previewingTemplate = signal<CatalogTemplate | null>(null);
  readonly previewHtml = signal<string>('');
  readonly isPreviewLoading = signal(false);

  ngOnInit(): void {
    this.loadTemplates();
  }

  loadTemplates(): void {
    this.isLoading.set(true);
    const category = this.selectedCategory() === 'All' ? undefined : this.selectedCategory();

    this.catalogService.getCatalogTemplates(this.currentPage(), this.pageSize(), category)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          this.templates.set(result.items);
          this.totalItems.set(result.totalCount);
          this.totalPages.set(result.totalPages);
          this.isLoading.set(false);
        },
        error: () => {
          this.isLoading.set(false);
          this.notifications.error('Failed to load template catalog');
        }
      });
  }

  onCategorySelect(category: string): void {
    if (this.selectedCategory() === category) return;
    this.selectedCategory.set(category);
    this.currentPage.set(1);
    this.loadTemplates();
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

  openPreview(template: CatalogTemplate): void {
    this.previewingTemplate.set(template);
    this.previewHtml.set('');
    this.isPreviewLoading.set(true);

    const dialogRef = this.dialog.open(this.previewDialogTemplate, {
      width: '850px',
      maxWidth: '95vw',
      maxHeight: '90vh'
    });

    this.catalogService.getCatalogTemplateContent(template.id).subscribe({
      next: (content) => {
        this.previewHtml.set(content.html);
        this.isPreviewLoading.set(false);
      },
      error: () => {
        this.isPreviewLoading.set(false);
        this.notifications.error('Failed to load template preview');
      }
    });

    dialogRef.afterClosed().subscribe(() => {
      this.previewingTemplate.set(null);
      this.previewHtml.set('');
    });
  }

  useTemplate(template: CatalogTemplate): void {
    this.cloningTemplateId.set(template.id);

    // 1. Fetch content from catalog
    this.catalogService.getCatalogTemplateContent(template.id).subscribe({
      next: (content) => {
        // 2. Create template in tenant workspace
        this.templatesService.createTemplate({
          name: template.name,
          subject: template.subject,
          description: template.description,
          isVisualTemplate: true,
          isDraft: true
        }).subscribe({
          next: (created) => {
            // 3. Upload content to the newly cloned template
            this.templatesService.updateTemplateContent(created.id, content.html, content.designJson).subscribe({
              next: () => {
                this.cloningTemplateId.set(null);
                this.notifications.success(`"${template.name}" cloned into your workspace!`);
                // 4. Navigate directly to the editor
                this.router.navigate(['/templates', created.id, 'editor']);
              },
              error: () => {
                this.cloningTemplateId.set(null);
                this.notifications.error('Template created, but failed to upload content.');
              }
            });
          },
          error: () => {
            this.cloningTemplateId.set(null);
            this.notifications.error('Failed to create cloned template in your workspace.');
          }
        });
      },
      error: () => {
        this.cloningTemplateId.set(null);
        this.notifications.error('Failed to load catalog template content.');
      }
    });
  }

  openCreateDialog(): void {
    const ref = this.dialog.open(CatalogTemplateFormDialogComponent, {
      width: '520px',
      data: { template: null }
    });

    ref.afterClosed().subscribe((created: CatalogTemplate | undefined) => {
      if (created) {
        this.loadTemplates();
        this.notifications.success('Catalog template created successfully');
        this.router.navigate(['/templates/catalog', created.id, 'editor']);
      }
    });
  }

  openEditDialog(template: CatalogTemplate): void {
    const ref = this.dialog.open(CatalogTemplateFormDialogComponent, {
      width: '520px',
      data: { template }
    });

    ref.afterClosed().subscribe((updated: CatalogTemplate | undefined) => {
      if (updated) {
        this.loadTemplates();
        this.notifications.success('Catalog template updated successfully');
      }
    });
  }

  openDeleteDialog(template: CatalogTemplate): void {
    const dialogRef = this.dialog.open(ConfirmDialogComponent, {
      width: '420px',
      data: {
        title: 'Delete Catalog Template',
        message: `Are you sure you want to delete "${template.name}" from the global catalog? This action cannot be undone.`,
        confirmText: 'Delete',
        confirmColor: 'warn'
      } as ConfirmDialogData
    });

    dialogRef.afterClosed().subscribe((confirmed) => {
      if (confirmed) {
        this.catalogService.deleteCatalogTemplate(template.id).subscribe({
          next: () => {
            this.loadTemplates();
            this.notifications.success('Catalog template deleted successfully');
          },
          error: () => {
            this.notifications.error('Failed to delete catalog template');
          }
        });
      }
    });
  }
}
