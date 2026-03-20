import { Component, OnInit, ViewChild, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { EmailEditorComponent, EmailEditorModule } from 'angular-email-editor';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatToolbarModule } from '@angular/material/toolbar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TemplatesService } from '../templates.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { environment } from '../../../../environments/environment';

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
            this.existingDesign = JSON.parse(content.designJson);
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
      'selectImage',
      (_data: unknown, done: (result: { url: string }) => void) => {
        const input = document.createElement('input');
        input.type = 'file';
        input.accept = 'image/jpeg,image/png,image/gif,image/webp';
        input.onchange = () => {
          const file = input.files?.[0];
          if (!file) return;
          this.templatesService.uploadImage(file).subscribe({
            next: ({ url }) => done({ url }),
            error: () => this.notifications.error('Failed to upload image')
          });
        };
        input.click();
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

  back(): void {
    this.router.navigate(['/templates']);
  }
}
