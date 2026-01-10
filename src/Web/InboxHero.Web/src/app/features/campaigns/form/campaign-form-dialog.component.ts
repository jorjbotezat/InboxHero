import { Component, Inject, inject, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatDialogModule, MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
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
    CommonModule,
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

  form: FormGroup;
  isSubmitting = false;
  isLoadingData = signal(true);

  templates = signal<EmailTemplate[]>([]);
  segments = signal<Segment[]>([]);

  get isEditMode(): boolean {
    return !!this.data.campaign;
  }

  get dialogTitle(): string {
    return this.isEditMode ? 'Edit Campaign' : 'Create New Campaign';
  }

  constructor(
    public dialogRef: MatDialogRef<CampaignFormDialogComponent>,
    @Inject(MAT_DIALOG_DATA) public data: CampaignFormDialogData
  ) {
    this.form = this.fb.group({
      name: [data.campaign?.name || '', [Validators.required, Validators.maxLength(200)]],
      templateId: [data.campaign?.templateId || '', Validators.required],
      segmentId: [data.campaign?.segmentId || '', Validators.required],
      fromName: [data.campaign?.fromName || '', [Validators.required, Validators.maxLength(200)]],
      fromEmail: [data.campaign?.fromEmail || '', [Validators.required, Validators.email, Validators.maxLength(200)]],
      subject: [data.campaign?.subject || '', [Validators.required, Validators.maxLength(300)]]
    });
  }

  ngOnInit(): void {
    this.loadDropdownData();
  }

  private loadDropdownData(): void {
    let templatesLoaded = false;
    let segmentsLoaded = false;

    const checkComplete = () => {
      if (templatesLoaded && segmentsLoaded) {
        this.isLoadingData.set(false);
      }
    };

    this.templatesService.getTemplates(1, 100).subscribe({
      next: (result) => {
        this.templates.set(result.items.filter(t => !t.isDraft));
        templatesLoaded = true;
        checkComplete();
      },
      error: () => {
        templatesLoaded = true;
        checkComplete();
      }
    });

    this.segmentsService.getSegments(1, 100).subscribe({
      next: (result) => {
        this.segments.set(result.items);
        segmentsLoaded = true;
        checkComplete();
      },
      error: () => {
        segmentsLoaded = true;
        checkComplete();
      }
    });
  }

  onCancel(): void {
    this.dialogRef.close();
  }

  onSubmit(): void {
    if (this.form.invalid || this.isSubmitting) {
      this.form.markAllAsTouched();
      return;
    }

    this.isSubmitting = true;

    const request: CreateCampaignRequest = {
      name: this.form.value.name,
      templateId: this.form.value.templateId,
      segmentId: this.form.value.segmentId,
      fromName: this.form.value.fromName,
      fromEmail: this.form.value.fromEmail,
      subject: this.form.value.subject
    };

    this.campaignsService.createCampaign(request).subscribe({
      next: (campaign) => {
        this.isSubmitting = false;
        this.dialogRef.close(campaign);
      },
      error: () => {
        this.isSubmitting = false;
      }
    });
  }
}
