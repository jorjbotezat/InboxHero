import { Component, DestroyRef, OnInit, ViewChild, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { EmailEditorComponent, EmailEditorModule } from 'angular-email-editor';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatToolbarModule } from '@angular/material/toolbar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatDialog } from '@angular/material/dialog';
import { finalize, switchMap } from 'rxjs';
import { TemplatesService } from '../templates.service';
import { EmailTemplate } from '../models/template.model';
import { NotificationService } from '../../../shared/services/notification.service';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { environment } from '../../../../environments/environment';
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
};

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
  styleUrl: './unlayer-editor.component.scss'
})
export class UnlayerEditorComponent implements OnInit {
  @ViewChild(EmailEditorComponent) emailEditor!: EmailEditorComponent;

  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly templatesService = inject(TemplatesService);
  private readonly notifications = inject(NotificationService);
  private readonly dialog = inject(MatDialog);
  private readonly destroyRef = inject(DestroyRef);

  readonly templateId = this.route.snapshot.paramMap.get('id')!;
  readonly template = signal<EmailTemplate | null>(null);
  readonly isLoading = signal(true);
  readonly isSaving = signal(false);
  readonly isPublishing = signal(false);

  readonly editorOptions = {
    projectId: environment.unlayerProjectId,
    features: {
      stockImages: { enabled: false }
    }
  };

  private existingDesign: object | null = null;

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
              this.existingDesign = normalizeTemplateImageUrls(JSON.parse(content.designJson));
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
            next: ({ url }) => done({ progress: 100, url: resolveTemplateImageUrl(url) }),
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
      this.templatesService
        .updateTemplateContent(this.templateId, data.html, JSON.stringify(data.design))
        .pipe(
          switchMap(() => {
            this.template.update(t => (t ? { ...t, hasContent: true } : null));
            return this.templatesService.publishTemplate(this.templateId);
          }),
          takeUntilDestroyed(this.destroyRef),
          finalize(() => {
            this.isSaving.set(false);
            this.isPublishing.set(false);
          })
        )
        .subscribe({
          next: () => {
            this.template.update(t => (t ? { ...t, isDraft: false, hasContent: true } : null));
            this.notifications.success('Template saved & published! It is now available for campaigns.');
          },
          error: () => {
            this.notifications.error('Failed to save and publish template.');
          }
        });
    });
  }

  unpublish(): void {
    if (this.isPublishing()) return;

    const currentName = this.template()?.name ?? 'this template';
    const dialogRef = this.dialog.open(ConfirmDialogComponent, {
      width: '500px',
      maxWidth: '95vw',
      data: {
        title: 'Revert to Draft',
        message: `Are you sure you want to revert "${currentName}" to draft? Draft templates cannot be selected when creating new campaigns.`,
        confirmText: 'Revert to Draft',
        confirmColor: 'primary'
      } as ConfirmDialogData
    });

    dialogRef
      .afterClosed()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(confirmed => {
        if (!confirmed) return;

        this.isPublishing.set(true);
        this.templatesService
          .unpublishTemplate(this.templateId)
          .pipe(
            takeUntilDestroyed(this.destroyRef),
            finalize(() => this.isPublishing.set(false))
          )
          .subscribe({
            next: () => {
              this.template.update(t => (t ? { ...t, isDraft: true } : null));
              this.notifications.info('Template reverted to draft.');
            },
            error: () => {
              this.notifications.error('Failed to revert template to draft.');
            }
          });
      });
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
    this.router.navigate(['/templates']);
  }
}
