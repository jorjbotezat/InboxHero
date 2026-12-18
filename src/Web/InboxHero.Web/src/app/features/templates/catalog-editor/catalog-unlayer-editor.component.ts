import { Component, OnInit, ViewChild, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { EmailEditorComponent, EmailEditorModule } from 'angular-email-editor';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatToolbarModule } from '@angular/material/toolbar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { CatalogService } from '../catalog.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { environment } from '../../../../environments/environment';
import { RuntimeConfigService } from '../../../core/config/runtime-config.service';
import { normalizeTemplateImageUrls } from '../template-image-url.util';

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
  selector: 'app-catalog-unlayer-editor',
  standalone: true,
  imports: [
    EmailEditorModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatToolbarModule,
    MatTooltipModule
  ],
  templateUrl: './catalog-unlayer-editor.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './catalog-unlayer-editor.component.scss'
})
export class CatalogUnlayerEditorComponent implements OnInit {
  @ViewChild(EmailEditorComponent) emailEditor!: EmailEditorComponent;

  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly catalogService = inject(CatalogService);
  private readonly notifications = inject(NotificationService);
  private readonly runtimeConfig = inject(RuntimeConfigService);

  readonly templateId = this.route.snapshot.paramMap.get('id')!;
  readonly templateName = signal<string>('Catalog Template');
  readonly isLoading = signal(true);
  readonly isSaving = signal(false);

  readonly editorOptions = {
    projectId: environment.unlayerProjectId,
    features: {
      stockImages: false
    }
  };

  private existingDesign: Parameters<EmailEditorComponent['loadDesign']>[0] | null = null;

  ngOnInit(): void {
    // Fetch template metadata for title
    this.catalogService.getCatalogTemplate(this.templateId).subscribe({
      next: (tpl) => {
        this.templateName.set(tpl.name);
      },
      error: () => {}
    });

    // Fetch template content
    this.catalogService.getCatalogTemplateContent(this.templateId).subscribe({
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
  }

  save(): void {
    this.isSaving.set(true);
    this.emailEditor.exportHtml((data: { design: object; html: string }) => {
      this.catalogService
        .updateCatalogTemplateContent(this.templateId, data.html, JSON.stringify(data.design))
        .subscribe({
          next: () => {
            this.isSaving.set(false);
            this.notifications.success('Catalog template saved successfully');
          },
          error: () => this.isSaving.set(false)
        });
    });
  }

  back(): void {
    void this.router.navigate(['/templates/catalog']);
  }
}
