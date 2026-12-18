import { Component, DestroyRef, OnInit, ViewChild, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { EmailEditorComponent, EmailEditorModule } from 'angular-email-editor';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatToolbarModule } from '@angular/material/toolbar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatDialog } from '@angular/material/dialog';
import { finalize } from 'rxjs';
import { TemplatesService } from '../templates.service';
import { EmailTemplate } from '../models/template.model';
import { NotificationService } from '../../../shared/services/notification.service';
import { confirmAndUnpublishTemplate, saveAndPublishTemplate } from '../template-publish.util';
import { environment } from '../../../../environments/environment';
import { RuntimeConfigService } from '../../../core/config/runtime-config.service';
import { ImageLibraryDialogComponent } from './image-library-dialog/image-library-dialog.component';
import { normalizeTemplateImageUrls, resolveTemplateImageUrl } from '../template-image-url.util';

const BLANK_DESIGN = {
  counters: { u_column: 1, u_row: 1, u_content_text: 1 },
  body: {
    rows: [],
    values: {
      backgroundColor: '#f4f4f4',
      defaultFontName: 'Arial',
      defaultFontSize: '14px',
      _meta: { htmlClassNames: 'u_body' }
    }
  }
} as unknown as Parameters<EmailEditorComponent['loadDesign']>[0];

@Component({
  selector: 'app-unlayer-editor',
  standalone: true,
  imports: [
    EmailEditorModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatToolbarModule,
    MatTooltipModule
  ],
  templateUrl: './unlayer-editor.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './unlayer-editor.component.scss'
})
export class UnlayerEditorComponent implements OnInit {
  @ViewChild(EmailEditorComponent) emailEditor!: EmailEditorComponent;

  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly templatesService = inject(TemplatesService);
  private readonly notifications = inject(NotificationService);
  private readonly dialog = inject(MatDialog);
  private readonly runtimeConfig = inject(RuntimeConfigService);
  private readonly destroyRef = inject(DestroyRef);

  readonly templateId = this.route.snapshot.paramMap.get('id')!;
  readonly template = signal<EmailTemplate | null>(null);
  readonly isLoading = signal(true);
  readonly isSaving = signal(false);
  readonly isPublishing = signal(false);

  readonly editorOptions = {
    projectId: environment.unlayerProjectId,
    features: {
      stockImages: false
    }
  };

  private existingDesign: Parameters<EmailEditorComponent['loadDesign']>[0] | null = null;

  ngOnInit(): void {
    // Load template metadata
    this.templatesService
      .getTemplate(this.templateId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (template) => {
          this.template.set(template);
        },
        error: () => {}
      });

    // Load template content
    this.templatesService
      .getTemplateContent(this.templateId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (content) => {
          if (content.designJson) {
            try {
              this.existingDesign = normalizeTemplateImageUrls(
                JSON.parse(content.designJson),
                this.runtimeConfig.apiUrl
              );
            } catch {
              this.existingDesign = null;
            }
          }
          this.isLoading.set(false);
        },
        error: () => this.isLoading.set(false)
      });
  }

  editorLoaded(): void {
    this.emailEditor.loadDesign(this.existingDesign ?? BLANK_DESIGN);

    this.emailEditor.editor.registerCallback(
      'image',
      (file: { attachments: File[] }, done: (result: { progress: number; url: string }) => void) => {
        const attachment = file.attachments[0];
        if (!attachment) return;
        this.templatesService
          .uploadImage(attachment)
          .pipe(takeUntilDestroyed(this.destroyRef))
          .subscribe({
            next: ({ url }) => done({ progress: 100, url: resolveTemplateImageUrl(url, this.runtimeConfig.apiUrl) }),
            error: () => this.notifications.error('Failed to upload image')
          });
      }
    );
  }

  save(): void {
    if (this.isSaving() || this.isPublishing()) return;
    this.isSaving.set(true);

    this.emailEditor.exportHtml((data: { design: object; html: string }) => {
      this.templatesService
        .updateTemplateContent(this.templateId, data.html, JSON.stringify(data.design))
        .pipe(
          takeUntilDestroyed(this.destroyRef),
          finalize(() => this.isSaving.set(false))
        )
        .subscribe({
          next: () => {
            this.template.update(t => (t ? { ...t, hasContent: true } : null));
            this.notifications.success(this.template()?.isDraft ? 'Draft saved' : 'Template saved');
          },
          error: () => this.notifications.error('Failed to save template content.')
        });
    });
  }

  saveAndPublish(): void {
    if (this.isSaving() || this.isPublishing()) return;

    this.isSaving.set(true);
    this.isPublishing.set(true);

    this.emailEditor.exportHtml((data: { design: object; html: string }) => {
      saveAndPublishTemplate(
        {
          templatesService: this.templatesService,
          notifications: this.notifications,
          destroyRef: this.destroyRef,
          template: this.template,
          isSaving: this.isSaving,
          isPublishing: this.isPublishing
        },
        this.templateId,
        this.templatesService.updateTemplateContent(this.templateId, data.html, JSON.stringify(data.design))
      );
    });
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
      this.templateId
    );
  }

  openImageLibrary(): void {
    const ref = this.dialog.open(ImageLibraryDialogComponent, {
      width: '780px',
      maxHeight: '90vh'
    });
    ref
      .afterClosed()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((url: string | undefined) => {
        if (!url) return;
        navigator.clipboard
          .writeText(url)
          .then(() => {
            this.notifications.success('Image URL copied — paste it into an Image block URL field');
          })
          .catch(() => {
            this.notifications.error('Failed to copy image URL');
          });
      });
  }

  back(): void {
    void this.router.navigate(['/templates']);
  }
}
