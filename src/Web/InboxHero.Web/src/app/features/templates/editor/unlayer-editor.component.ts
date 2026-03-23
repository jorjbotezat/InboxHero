import { Component, OnInit, ViewChild, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { EmailEditorComponent, EmailEditorModule } from 'angular-email-editor';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatToolbarModule } from '@angular/material/toolbar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { TemplatesService } from '../templates.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { environment } from '../../../../environments/environment';
import { ImageLibraryDialogComponent } from './image-library-dialog/image-library-dialog.component';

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
    MatTooltipModule,
    MatDialogModule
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

  readonly templateId = this.route.snapshot.paramMap.get('id')!;
  readonly isLoading = signal(true);
  readonly isSaving = signal(false);

  readonly editorOptions = {
    projectId: environment.unlayerProjectId,
    features: {
      stockImages: { enabled: false }
    }
  };

  private existingDesign: object | null = null;

  ngOnInit(): void {
    this.templatesService.getTemplateContent(this.templateId).subscribe({
      next: (content) => {
        if (content.designJson) {
          try {
            // Rewrite any baked-in API origins to the current environment URL.
            // This handles designs saved with a different origin (e.g. http→https migration).
            const normalized = content.designJson.replace(
              /https?:\/\/localhost:\d+\/api/g,
              environment.apiUrl
            );
            this.existingDesign = JSON.parse(normalized);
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
        this.templatesService.uploadImage(attachment).subscribe({
          next: ({ url }) => done({ progress: 100, url }),
          error: () => this.notifications.error('Failed to upload image')
        });
      }
    );
  }

  save(): void {
    this.isSaving.set(true);
    this.emailEditor.exportHtml((data: { design: object; html: string }) => {
      this.templatesService
        .updateTemplateContent(this.templateId, data.html, JSON.stringify(data.design))
        .subscribe({
          next: () => {
            this.isSaving.set(false);
            this.notifications.success('Template saved');
          },
          error: () => this.isSaving.set(false)
        });
    });
  }

  openImageLibrary(): void {
    const ref = this.dialog.open(ImageLibraryDialogComponent, {
      width: '780px',
      maxHeight: '90vh'
    });
    ref.afterClosed().subscribe((url: string | undefined) => {
      if (!url) return;
      navigator.clipboard.writeText(url).then(() => {
        this.notifications.success('Image URL copied — paste it into an Image block URL field');
      });
    });
  }

  back(): void {
    this.router.navigate(['/templates']);
  }
}
