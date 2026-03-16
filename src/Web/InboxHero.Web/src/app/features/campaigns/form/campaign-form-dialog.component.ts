import { Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatDialogModule, MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { forkJoin } from 'rxjs';
import { Campaign, CreateCampaignRequest } from '../models/campaign.model';
import { CampaignsService } from '../campaigns.service';
import { TemplatesService } from '../../templates/templates.service';
import { SegmentsService } from '../../segments/segments.service';
import { EmailTemplate } from '../../templates/models/template.model';
import { Segment } from '../../segments/models/segment.model';

export interface CampaignFormDialogData {
  campaign: Campaign | null;
}

@Component({
  selector: 'app-campaign-form-dialog',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatButtonModule,
    MatProgressSpinnerModule
  ],
  templateUrl: './campaign-form-dialog.component.html',
  styleUrl: './campaign-form-dialog.component.scss'
})
export class CampaignFormDialogComponent implements OnInit {
  private fb = inject(FormBuilder);
  private campaignsService = inject(CampaignsService);
  private templatesService = inject(TemplatesService);
  private segmentsService = inject(SegmentsService);
  dialogRef = inject(MatDialogRef<CampaignFormDialogComponent>);
  data = inject<CampaignFormDialogData>(MAT_DIALOG_DATA);

  isSubmitting = signal(false);
  isLoadingData = signal(true);
  templates = signal<EmailTemplate[]>([]);
  segments = signal<Segment[]>([]);

  form: FormGroup = this.fb.group({
    name: [this.data.campaign?.name ?? '', [Validators.required, Validators.maxLength(200)]],
    templateId: [this.data.campaign?.templateId ?? '', Validators.required],
    segmentId: [this.data.campaign?.segmentId ?? '', Validators.required],
    fromName: [this.data.campaign?.fromName ?? '', [Validators.required, Validators.maxLength(200)]],
    fromEmail: [this.data.campaign?.fromEmail ?? '', [Validators.required, Validators.email, Validators.maxLength(200)]],
    subject: [this.data.campaign?.subject ?? '', [Validators.required, Validators.maxLength(300)]]
  });

  get isEditMode(): boolean {
    return !!this.data.campaign;
  }

  get dialogTitle(): string {
    return this.isEditMode ? 'Edit Campaign' : 'Create New Campaign';
  }

  ngOnInit(): void {
    this.loadDropdownData();
  }

  private loadDropdownData(): void {
    this.isLoadingData.set(true);
    forkJoin({
      templates: this.templatesService.getTemplates(1, 100),
      segments: this.segmentsService.getSegments(1, 100)
    }).subscribe({
      next: ({ templates, segments }) => {
        this.templates.set(templates.items.filter((t: any) => !t.isDraft));
        this.segments.set(segments.items);
        this.isLoadingData.set(false);
      },
      error: () => this.isLoadingData.set(false)
    });
  }

  onCancel(): void {
    this.dialogRef.close();
  }

  onSubmit(): void {
    if (this.form.invalid || this.isSubmitting()) {
      this.form.markAllAsTouched();
      return;
    }

    this.isSubmitting.set(true);

    const request: CreateCampaignRequest = {
      name: this.form.value.name,
      templateId: this.form.value.templateId,
      segmentId: this.form.value.segmentId,
      fromName: this.form.value.fromName,
      fromEmail: this.form.value.fromEmail,
      subject: this.form.value.subject
    };

    this.campaignsService.createCampaign(request).subscribe({
      next: campaign => {
        this.isSubmitting.set(false);
        this.dialogRef.close(campaign);
      },
      error: () => this.isSubmitting.set(false)
    });
  }
}
