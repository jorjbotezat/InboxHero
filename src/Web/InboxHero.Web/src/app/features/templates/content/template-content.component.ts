import { Component, OnInit, inject, signal, DestroyRef, ChangeDetectionStrategy } from '@angular/core';
import { Router, ActivatedRoute, RouterModule } from '@angular/router';
import { ReactiveFormsModule, FormControl, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatDialog } from '@angular/material/dialog';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { finalize } from 'rxjs';
import { TemplatesService } from '../templates.service';
import { EmailTemplate } from '../models/template.model';
import { NotificationService } from '../../../shared/services/notification.service';
import { confirmAndUnpublishTemplate, saveAndPublishTemplate } from '../template-publish.util';

@Component({
  selector: 'app-template-content',
  standalone: true,
  imports: [
    RouterModule,
    ReactiveFormsModule,
    MatButtonModule,
    MatIconModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatProgressSpinnerModule,
    MatTooltipModule
  ],
  templateUrl: './template-content.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './template-content.component.scss'
})
export class TemplateContentComponent implements OnInit {
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private templatesService = inject(TemplatesService);
  private notifications = inject(NotificationService);
  private dialog = inject(MatDialog);
  private destroyRef = inject(DestroyRef);

  templateId = signal<string>('');
  template = signal<EmailTemplate | null>(null);
  isLoading = signal(false);
  isSaving = signal(false);
  isPublishing = signal(false);

  contentControl = new FormControl('', { nonNullable: true, validators: [Validators.required] });

  ngOnInit(): void {
    this.route.paramMap
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(params => {
        const id = params.get('id') ?? '';
        if (!id) {
          void this.router.navigate(['/templates']);
          return;
        }
        this.templateId.set(id);
        this.loadTemplateMetadata(id);
        this.loadContent(id);
      });
  }

  private loadTemplateMetadata(id: string): void {
    this.templatesService.getTemplate(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (template) => {
          this.template.set(template);
        },
        error: () => {}
      });
  }

  private loadContent(id: string): void {
    this.isLoading.set(true);
    this.templatesService.getTemplateContent(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ html }) => {
          this.contentControl.setValue(html);
          this.isLoading.set(false);
        },
        error: () => {
          this.isLoading.set(false);
        }
      });
  }

  save(): void {
    if (this.contentControl.invalid || this.isSaving() || this.isPublishing()) return;
    this.isSaving.set(true);
    this.templatesService.updateTemplateContent(this.templateId(), this.contentControl.value)
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => this.isSaving.set(false))
      )
      .subscribe({
        next: () => {
          this.template.update(t => (t ? { ...t, hasContent: true } : null));
          this.notifications.success(this.template()?.isDraft ? 'Draft saved' : 'Template content saved');
        },
        error: () => {
          this.notifications.error('Failed to save template content.');
        }
      });
  }

  saveAndPublish(): void {
    if (this.contentControl.invalid || this.isSaving() || this.isPublishing()) return;
    this.isSaving.set(true);
    this.isPublishing.set(true);

    saveAndPublishTemplate(
      {
        templatesService: this.templatesService,
        notifications: this.notifications,
        destroyRef: this.destroyRef,
        template: this.template,
        isSaving: this.isSaving,
        isPublishing: this.isPublishing
      },
      this.templateId(),
      this.templatesService.updateTemplateContent(this.templateId(), this.contentControl.value)
    );
  }

  unpublish(): void {
    confirmAndUnpublishTemplate(
      {
        templatesService: this.templatesService,
        notifications: this.notifications,
        destroyRef: this.destroyRef,
        dialog: this.dialog,
        template: this.template,
        isPublishing: this.isPublishing
      },
      this.templateId()
    );
  }
}
