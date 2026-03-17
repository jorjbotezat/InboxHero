import { Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { FormsModule } from '@angular/forms';
import { TemplatesService } from '../templates.service';
import { NotificationService } from '../../../shared/services/notification.service';

@Component({
  selector: 'app-template-content',
  standalone: true,
  imports: [
    RouterLink,
    FormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatProgressSpinnerModule
  ],
  templateUrl: './template-content.component.html',
  styleUrl: './template-content.component.scss'
})
export class TemplateContentComponent implements OnInit {
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private templatesService = inject(TemplatesService);
  private notifications = inject(NotificationService);
  private destroyRef = inject(DestroyRef);

  templateId = this.route.snapshot.paramMap.get('id')!;

  htmlContent = signal('');
  isLoading = signal(false);
  isSaving = signal(false);

  ngOnInit(): void {
    this.loadContent();
  }

  private loadContent(): void {
    this.isLoading.set(true);
    this.templatesService
      .getTemplateContent(this.templateId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: result => {
          this.htmlContent.set(result.htmlContent);
          this.isLoading.set(false);
        },
        error: () => {
          this.notifications.error('Failed to load template content');
          this.isLoading.set(false);
        }
      });
  }

  save(): void {
    this.isSaving.set(true);
    this.templatesService
      .updateTemplateContent(this.templateId, this.htmlContent())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.notifications.success('Template content saved successfully');
          this.isSaving.set(false);
        },
        error: () => {
          this.notifications.error('Failed to save template content');
          this.isSaving.set(false);
        }
      });
  }
}
