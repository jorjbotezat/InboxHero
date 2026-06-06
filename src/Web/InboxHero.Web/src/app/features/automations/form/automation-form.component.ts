import { Component, OnInit, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { ActivatedRoute } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { AutomationsService } from '../automations.service';
import {
  AutomationJourney,
  CreateAutomationJourneyRequest,
  UpdateAutomationJourneyRequest
} from '../models/automation.model';
import { NotificationService } from '../../../shared/services/notification.service';
import { TemplatesService } from '../../templates/templates.service';
import { SegmentsService } from '../../segments/segments.service';
import { EmailTemplate } from '../../templates/models/template.model';
import { Segment } from '../../segments/models/segment.model';
import { PaginatedResult } from '../../../core/models/paginated-result.model';

@Component({
  selector: 'app-automation-form',
  standalone: true,
  imports: [
    RouterLink,
    ReactiveFormsModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule
  ],
  templateUrl: './automation-form.component.html',
  styleUrl: './automation-form.component.scss'
})
export class AutomationFormComponent implements OnInit {
  private fb = inject(FormBuilder);
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private automationsService = inject(AutomationsService);
  private templatesService = inject(TemplatesService);
  private segmentsService = inject(SegmentsService);
  private notifications = inject(NotificationService);

  journeyId = signal<string | null>(null);
  isLoading = signal(false);
  isSubmitting = signal(false);
  isLoadingOptions = signal(true);
  templates = signal<EmailTemplate[]>([]);
  segments = signal<Segment[]>([]);

  form = this.fb.nonNullable.group({
    name: ['', [Validators.required, Validators.maxLength(200)]],
    segmentId: ['', Validators.required],
    templateId: ['', Validators.required],
    fromName: ['', [Validators.required, Validators.maxLength(200)]],
    fromEmail: ['', [Validators.required, Validators.email, Validators.maxLength(200)]],
    subject: ['', [Validators.required, Validators.maxLength(300)]]
  });

  get isEditMode(): boolean {
    return this.journeyId() !== null;
  }

  ngOnInit(): void {
    this.journeyId.set(this.route.snapshot.paramMap.get('id'));
    this.loadSelectData();

    if (this.journeyId()) {
      this.loadJourney(this.journeyId()!);
    }
  }

  private loadSelectData(): void {
    const emptyTemplates: PaginatedResult<EmailTemplate> = {
      items: [],
      page: 1,
      pageSize: 100,
      totalCount: 0,
      totalPages: 0,
      hasPreviousPage: false,
      hasNextPage: false
    };
    const emptySegments: PaginatedResult<Segment> = {
      items: [],
      page: 1,
      pageSize: 100,
      totalCount: 0,
      totalPages: 0,
      hasPreviousPage: false,
      hasNextPage: false
    };

    this.isLoadingOptions.set(true);
    forkJoin([
      this.templatesService.getTemplates(1, 100).pipe(catchError(() => of(emptyTemplates))),
      this.segmentsService.getSegments(1, 100).pipe(catchError(() => of(emptySegments)))
    ]).subscribe({
      next: ([templatesResult, segmentsResult]) => {
        this.templates.set(templatesResult.items.filter((template: EmailTemplate) => !template.isDraft));
        this.segments.set(segmentsResult.items);
        this.isLoadingOptions.set(false);
      },
      error: () => this.isLoadingOptions.set(false)
    });
  }

  private loadJourney(id: string): void {
    this.isLoading.set(true);
    this.automationsService.getJourney(id).subscribe({
      next: (journey: AutomationJourney) => {
        this.form.patchValue({
          name: journey.name,
          segmentId: journey.segmentId,
          templateId: journey.templateId,
          fromName: journey.fromName,
          fromEmail: journey.fromEmail,
          subject: journey.subject
        });
        this.isLoading.set(false);
      },
      error: () => {
        this.isLoading.set(false);
        this.router.navigate(['/automations']);
      }
    });
  }

  onSubmit(): void {
    if (this.form.invalid || this.isSubmitting()) {
      this.form.markAllAsTouched();
      return;
    }

    this.isSubmitting.set(true);

    if (this.isEditMode) {
      const request: UpdateAutomationJourneyRequest = this.form.getRawValue();
      this.automationsService.updateJourney(this.journeyId()!, request).subscribe({
        next: () => {
          this.notifications.success('Automation updated successfully');
          this.router.navigate(['/automations']);
        },
        error: () => this.isSubmitting.set(false)
      });
      return;
    }

    const request: CreateAutomationJourneyRequest = this.form.getRawValue();
    this.automationsService.createJourney(request).subscribe({
      next: () => {
        this.notifications.success('Automation created successfully');
        this.router.navigate(['/automations']);
      },
      error: () => this.isSubmitting.set(false)
    });
  }
}
