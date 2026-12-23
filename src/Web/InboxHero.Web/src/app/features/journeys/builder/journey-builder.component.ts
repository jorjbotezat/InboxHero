import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatMenuModule } from '@angular/material/menu';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { catchError, forkJoin, of } from 'rxjs';
import { JourneysService } from '../journeys.service';
import { CampaignsService } from '../../campaigns/campaigns.service';
import { SegmentsService } from '../../segments/segments.service';
import { TemplatesService } from '../../templates/templates.service';
import { Campaign } from '../../campaigns/models/campaign.model';
import { Segment } from '../../segments/models/segment.model';
import { EmailTemplate } from '../../templates/models/template.model';
import { NotificationService } from '../../../shared/services/notification.service';
import {
  DelayDurationUnit,
  JourneyConditionKind,
  JourneyEngagementOperator,
  JourneyMetricsSnapshot,
  JourneyNodeDefinition,
  JourneyNodeMetricsItem,
  JourneyNodeType,
  JourneyResponse,
  JourneyStatus,
  JourneyTriggerType,
  ReEnrollmentPolicy
} from '../models/journey.model';
import {
  EdgeBranchKind,
  NODE_HEIGHT,
  NODE_WIDTH,
  computeJourneyDagLayout
} from './journey-dag-layout.util';
import { JourneyEnrollmentsDrawerComponent } from '../drawers/journey-enrollments-drawer.component';
import { JourneyHistoryDrawerComponent } from '../drawers/journey-history-drawer.component';

@Component({
  selector: 'app-journey-builder',
  standalone: true,
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatIconModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatCheckboxModule,
    MatMenuModule,
    MatTooltipModule,
    MatProgressSpinnerModule,
    JourneyEnrollmentsDrawerComponent,
    JourneyHistoryDrawerComponent
  ],
  templateUrl: './journey-builder.component.html',
  styleUrl: './journey-builder.component.scss'
})
export class JourneyBuilderComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly journeysService = inject(JourneysService);
  private readonly campaignsService = inject(CampaignsService);
  private readonly segmentsService = inject(SegmentsService);
  private readonly templatesService = inject(TemplatesService);
  private readonly notifications = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  readonly nodeWidth = NODE_WIDTH;
  readonly nodeHeight = NODE_HEIGHT;

  readonly journeyId = signal<string | null>(null);
  readonly name = signal('Untitled Journey');
  readonly description = signal('');
  readonly status = signal<JourneyStatus>('Draft');
  readonly reEnrollmentPolicy = signal<ReEnrollmentPolicy>('OnceEver');
  readonly activeVersionNumber = signal<number | null>(null);
  readonly nodes = signal<JourneyNodeDefinition[]>([
    { id: 'trigger', type: 'Trigger', label: 'Entry Trigger', triggerType: 'ContactCreated' }
  ]);

  readonly selectedNodeId = signal<string | null>('trigger');
  readonly activeDrawer = signal<'inspector' | 'enrollments' | 'history'>('inspector');
  readonly enrollmentFilterNodeId = signal<string | null>(null);
  readonly zoom = signal(1);
  readonly isLoading = signal(false);
  readonly isSaving = signal(false);

  // Reference pickers
  readonly segments = signal<Segment[]>([]);
  readonly broadcastCampaigns = signal<Campaign[]>([]);
  readonly journeyCampaigns = signal<Campaign[]>([]);
  readonly templates = signal<EmailTemplate[]>([]);

  // Inline JourneyStep email creation form
  readonly showInlineEmailForm = signal(false);
  readonly inlineEmailName = signal('');
  readonly inlineEmailTemplateId = signal('');
  readonly inlineEmailSubject = signal('');
  readonly inlineEmailFromName = signal('');
  readonly inlineEmailFromEmail = signal('');
  readonly isCreatingInlineEmail = signal(false);

  // Live SSE metrics
  readonly metrics = signal<JourneyMetricsSnapshot | null>(null);

  readonly layout = computed(() => computeJourneyDagLayout(this.nodes()));
  readonly selectedNode = computed(
    () => this.nodes().find(n => n.id === this.selectedNodeId()) ?? null
  );
  readonly nodeMetricsMap = computed(() => {
    const map = new Map<string, JourneyNodeMetricsItem>();
    for (const item of this.metrics()?.nodes ?? []) {
      map.set(item.nodeId, item);
    }
    return map;
  });
  readonly otherNodesForMerge = computed(() => {
    const selectedId = this.selectedNodeId();
    return this.nodes().filter(n => n.type !== 'Trigger' && n.id !== selectedId);
  });

  ngOnInit(): void {
    this.loadReferenceData();

    const id = this.route.snapshot.paramMap.get('id');
    if (id && id !== 'new') {
      this.journeyId.set(id);
      this.loadJourney(id);
    }
  }

  selectNode(nodeId: string): void {
    this.selectedNodeId.set(nodeId);
    this.activeDrawer.set('inspector');
    this.showInlineEmailForm.set(false);
  }

  addNodeAtSlot(sourceId: string, branch: EdgeBranchKind, type: JourneyNodeType): void {
    const newId = `${type.toLowerCase()}-${Date.now().toString(36)}`;
    const newNode = this.createDefaultNode(newId, type);

    this.nodes.update(list => [
      ...list.map(n => (n.id === sourceId ? this.assignBranchTarget(n, branch, newId) : n)),
      newNode
    ]);
    this.selectNode(newId);
  }

  connectSlotToExisting(sourceId: string, branch: EdgeBranchKind, targetId: string): void {
    if (sourceId === targetId) {
      return;
    }

    this.nodes.update(list =>
      list.map(n => (n.id === sourceId ? this.assignBranchTarget(n, branch, targetId) : n))
    );
  }

  deleteSelectedNode(): void {
    const current = this.selectedNode();
    if (!current || current.type === 'Trigger') {
      return;
    }

    this.nodes.update(list =>
      list
        .filter(n => n.id !== current.id)
        .map(n => ({
          ...n,
          nextNodeId: n.nextNodeId === current.id ? null : n.nextNodeId,
          trueNodeId: n.trueNodeId === current.id ? null : n.trueNodeId,
          falseNodeId: n.falseNodeId === current.id ? null : n.falseNodeId
        }))
    );
    this.selectedNodeId.set('trigger');
  }

  updateSelectedNode(patch: Partial<JourneyNodeDefinition>): void {
    const id = this.selectedNodeId();
    if (!id) {
      return;
    }

    this.nodes.update(list => list.map(n => (n.id === id ? { ...n, ...patch } : n)));
  }

  createInlineJourneyEmail(): void {
    if (
      !this.inlineEmailName().trim() ||
      !this.inlineEmailTemplateId() ||
      !this.inlineEmailSubject().trim() ||
      !this.inlineEmailFromName().trim() ||
      !this.inlineEmailFromEmail().trim()
    ) {
      return;
    }

    this.isCreatingInlineEmail.set(true);
    this.campaignsService
      .createCampaign({
        name: this.inlineEmailName().trim(),
        templateId: this.inlineEmailTemplateId(),
        fromName: this.inlineEmailFromName().trim(),
        fromEmail: this.inlineEmailFromEmail().trim(),
        subject: this.inlineEmailSubject().trim(),
        kind: 'JourneyStep',
        journeyId: this.journeyId()
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: created => {
          this.journeyCampaigns.update(list => [created, ...list]);
          this.updateSelectedNode({ campaignId: created.id, label: created.name });
          this.showInlineEmailForm.set(false);
          this.inlineEmailName.set('');
          this.inlineEmailSubject.set('');
          this.isCreatingInlineEmail.set(false);
          this.notifications.success(`Created Journey email "${created.name}"`);
        },
        error: () => {
          this.isCreatingInlineEmail.set(false);
        }
      });
  }

  saveDraft(): void {
    if (this.isSaving()) {
      return;
    }

    this.isSaving.set(true);
    const id = this.journeyId();
    const request = {
      name: this.name().trim() || 'Untitled Journey',
      description: this.description().trim() || null,
      reEnrollmentPolicy: this.reEnrollmentPolicy(),
      definition: { nodes: this.nodes() }
    };

    const obs = id
      ? this.journeysService.updateJourneyDraft(id, request)
      : this.journeysService.createJourney(request);

    obs.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: saved => {
        this.applyJourney(saved);
        this.isSaving.set(false);
        this.notifications.success('Journey draft saved');
        if (!id) {
          void this.router.navigate(['/journeys', saved.id], { replaceUrl: true });
        }
      },
      error: () => {
        this.isSaving.set(false);
      }
    });
  }

  publishJourney(): void {
    const id = this.journeyId();
    if (!id) {
      this.notifications.info('Save the draft before publishing.');
      return;
    }

    this.isSaving.set(true);
    this.journeysService
      .updateJourneyDraft(id, {
        name: this.name().trim() || 'Untitled Journey',
        description: this.description().trim() || null,
        reEnrollmentPolicy: this.reEnrollmentPolicy(),
        definition: { nodes: this.nodes() }
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.journeysService.publishJourney(id)
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe({
              next: published => {
                this.applyJourney(published);
                this.isSaving.set(false);
                this.notifications.success(`Published Journey v${published.activeVersionNumber}`);
                this.subscribeToMetrics(published.id);
              },
              error: () => {
                this.isSaving.set(false);
              }
            });
        },
        error: () => {
          this.isSaving.set(false);
        }
      });
  }

  togglePauseResume(): void {
    const id = this.journeyId();
    if (!id) {
      return;
    }

    const obs = this.status() === 'Active'
      ? this.journeysService.pauseJourney(id)
      : this.journeysService.resumeJourney(id);

    obs.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: updated => {
        this.applyJourney(updated);
        this.notifications.success(`Journey ${updated.status.toLowerCase()}`);
      },
      error: () => {}
    });
  }

  openEnrollments(nodeId: string | null = null): void {
    this.enrollmentFilterNodeId.set(nodeId);
    this.activeDrawer.set('enrollments');
  }

  openHistory(): void {
    this.activeDrawer.set('history');
  }

  zoomIn(): void {
    this.zoom.update(z => Math.min(1.5, Number((z + 0.1).toFixed(2))));
  }

  zoomOut(): void {
    this.zoom.update(z => Math.max(0.6, Number((z - 0.1).toFixed(2))));
  }

  resetZoom(): void {
    this.zoom.set(1);
  }

  getNodeSummary(node: JourneyNodeDefinition): string {
    switch (node.type) {
      case 'Trigger':
        return node.triggerType ?? 'Select Trigger';
      case 'SendEmail': {
        const match = this.journeyCampaigns().find(c => c.id === node.campaignId);
        return match ? match.name : 'Select Journey Email';
      }
      case 'Delay':
        return `Wait ${node.durationValue ?? 1} ${node.durationUnit ?? 'Hours'}`;
      case 'Condition':
        return node.conditionKind === 'Engagement'
          ? (node.engagementOperator ?? 'Engagement Check')
          : 'Segment / Attribute Check';
    }
  }

  getNodeIcon(type: JourneyNodeType): string {
    switch (type) {
      case 'Trigger':
        return 'bolt';
      case 'SendEmail':
        return 'mail';
      case 'Delay':
        return 'schedule';
      case 'Condition':
        return 'call_split';
    }
  }

  private loadJourney(id: string): void {
    this.isLoading.set(true);
    this.journeysService.getJourney(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: journey => {
          this.applyJourney(journey);
          this.isLoading.set(false);
          if (journey.status !== 'Draft') {
            this.subscribeToMetrics(journey.id);
          }
        },
        error: () => {
          this.isLoading.set(false);
        }
      });
  }

  private subscribeToMetrics(id: string): void {
    this.journeysService.streamMetrics(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: snapshot => this.metrics.set(snapshot),
        error: () => {}
      });
  }

  private applyJourney(journey: JourneyResponse): void {
    this.journeyId.set(journey.id);
    this.name.set(journey.name);
    this.description.set(journey.description ?? '');
    this.status.set(journey.status);
    this.reEnrollmentPolicy.set(journey.reEnrollmentPolicy);
    this.activeVersionNumber.set(journey.activeVersionNumber ?? null);
    if (journey.draftDefinition?.nodes?.length) {
      this.nodes.set(journey.draftDefinition.nodes);
    }
  }

  private loadReferenceData(): void {
    forkJoin({
      segments: this.segmentsService.getSegments(1, 100).pipe(catchError(() => of(null))),
      broadcasts: this.campaignsService.getCampaigns(1, 100, 'Broadcast').pipe(catchError(() => of(null))),
      journeySteps: this.campaignsService.getCampaigns(1, 100, 'JourneyStep').pipe(catchError(() => of(null))),
      templates: this.templatesService.getTemplates(1, 100).pipe(catchError(() => of(null)))
    })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(result => {
        if (result.segments) {
          this.segments.set(result.segments.items);
        }
        if (result.broadcasts) {
          this.broadcastCampaigns.set(result.broadcasts.items);
        }
        if (result.journeySteps) {
          this.journeyCampaigns.set(result.journeySteps.items);
        }
        if (result.templates) {
          this.templates.set(result.templates.items);
        }
      });
  }

  private createDefaultNode(id: string, type: JourneyNodeType): JourneyNodeDefinition {
    switch (type) {
      case 'SendEmail':
        return { id, type, label: 'Send Email' };
      case 'Delay':
        return { id, type, label: 'Wait Delay', durationValue: 1, durationUnit: 'Hours' };
      case 'Condition':
        return {
          id,
          type,
          label: 'If / Else Split',
          conditionKind: 'Engagement',
          engagementOperator: 'HasOpened'
        };
      default:
        return { id, type: 'Trigger', label: 'Trigger', triggerType: 'ContactCreated' };
    }
  }

  private assignBranchTarget(
    node: JourneyNodeDefinition,
    branch: EdgeBranchKind,
    targetId: string
  ): JourneyNodeDefinition {
    if (branch === 'true') {
      return { ...node, trueNodeId: targetId };
    }
    if (branch === 'false') {
      return { ...node, falseNodeId: targetId };
    }
    return { ...node, nextNodeId: targetId };
  }
}
