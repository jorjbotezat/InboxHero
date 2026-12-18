import { Component, inject, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { MatDialogRef, MatDialogModule } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { TemplatesService } from '../../templates.service';
import { NotificationService } from '../../../../shared/services/notification.service';
import { TenantImage } from '../../models/template.model';
import { RuntimeConfigService } from '../../../../core/config/runtime-config.service';
import { resolveTemplateImageUrl } from '../../template-image-url.util';

@Component({
  selector: 'app-image-library-dialog',
  standalone: true,
  imports: [
    MatDialogModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    MatPaginatorModule
  ],
  templateUrl: './image-library-dialog.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './image-library-dialog.component.scss'
})
export class ImageLibraryDialogComponent {
  private readonly dialogRef = inject(MatDialogRef<ImageLibraryDialogComponent>);
  private readonly templatesService = inject(TemplatesService);
  private readonly notifications = inject(NotificationService);
  private readonly runtimeConfig = inject(RuntimeConfigService);

  readonly images = signal<TenantImage[]>([]);
  readonly isLoading = signal(true);
  readonly isUploading = signal(false);
  readonly totalCount = signal(0);
  readonly page = signal(0);
  readonly pageSize = signal(12);

  readonly isEmpty = computed(() => !this.isLoading() && this.images().length === 0);

  constructor() {
    this.loadImages();
  }

  loadImages(): void {
    this.isLoading.set(true);
    this.templatesService.listImages(this.page() + 1, this.pageSize()).subscribe({
      next: (result) => {
        this.images.set(result.items);
        this.totalCount.set(result.totalCount);
        this.isLoading.set(false);
      },
      error: () => {
        this.isLoading.set(false);
        this.notifications.error('Failed to load images');
      }
    });
  }

  onPageChange(event: PageEvent): void {
    this.page.set(event.pageIndex);
    this.pageSize.set(event.pageSize);
    this.loadImages();
  }

  triggerUpload(): void {
    const input = document.createElement('input');
    input.type = 'file';
    input.accept = 'image/jpeg,image/png,image/gif,image/webp';
    input.onchange = () => {
      const file = input.files?.[0];
      if (!file) return;
      this.uploadFile(file);
    };
    input.click();
  }

  private uploadFile(file: File): void {
    this.isUploading.set(true);
    this.templatesService.uploadImage(file).subscribe({
      next: () => {
        this.isUploading.set(false);
        this.notifications.success('Image uploaded');
        this.page.set(0);
        this.loadImages();
      },
      error: () => {
        this.isUploading.set(false);
        this.notifications.error('Failed to upload image');
      }
    });
  }

  select(image: TenantImage): void {
    this.dialogRef.close(resolveTemplateImageUrl(image.url, this.runtimeConfig.apiUrl));
  }

  thumbUrl(image: TenantImage): string {
    return resolveTemplateImageUrl(image.url, this.runtimeConfig.apiUrl);
  }

  formatSize(bytes: number): string {
    if (bytes < 1024) return `${bytes} B`;
    if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
    return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
  }
}
