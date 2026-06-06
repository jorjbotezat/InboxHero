import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { AutomationJourney, JourneyStatus } from '../models/automation.model';
import { AutomationsService } from '../automations.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';
import { AuthorizationService } from '../../../core/auth/authorization.service';
import { PaginatedResult } from '../../../core/models/paginated-result.model';

@Component({
  selector: 'app-automation-list',
  standalone: true,
  imports: [
    DatePipe,
    RouterLink,
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    PaginationComponent
  ],
  templateUrl: './automation-list.component.html',
  styleUrl: './automation-list.component.scss'
})
export class AutomationListComponent implements OnInit {
  private automationsService = inject(AutomationsService);
  private notifications = inject(NotificationService);
  private authz = inject(AuthorizationService);

  journeys = signal<AutomationJourney[]>([]);
  currentPage = signal(1);
  pageSize = signal(10);
  totalItems = signal(0);
  totalPages = signal(0);
  isLoading = signal(false);
  actionJourneyId = signal<string | null>(null);

  canManage = this.authz.canManageCampaigns;

  displayedColumns = computed(() => {
    const columns = ['name', 'status', 'segmentId', 'templateId', 'lastModifiedAt'];
    if (this.canManage()) {
      columns.push('actions');
    }
    return columns;
  });

  ngOnInit(): void {
    this.loadJourneys();
  }

  loadJourneys(): void {
    this.isLoading.set(true);
    this.automationsService.getJourneys(this.currentPage(), this.pageSize()).subscribe({
      next: (result: PaginatedResult<AutomationJourney>) => {
        this.journeys.set(result.items);
        this.totalItems.set(result.totalCount);
        this.totalPages.set(result.totalPages);
        this.isLoading.set(false);
      },
      error: () => this.isLoading.set(false)
    });
  }

  onPageChange(page: number): void {
    this.currentPage.set(page);
    this.loadJourneys();
  }

  onPageSizeChange(size: number): void {
    this.pageSize.set(size);
  }

  activate(journey: AutomationJourney): void {
    this.actionJourneyId.set(journey.id);
    this.automationsService.activateJourney(journey.id).subscribe({
      next: () => {
        this.notifications.success('Automation activated');
        this.actionJourneyId.set(null);
        this.loadJourneys();
      },
      error: () => this.actionJourneyId.set(null)
    });
  }

  pause(journey: AutomationJourney): void {
    this.actionJourneyId.set(journey.id);
    this.automationsService.pauseJourney(journey.id).subscribe({
      next: () => {
        this.notifications.success('Automation paused');
        this.actionJourneyId.set(null);
        this.loadJourneys();
      },
      error: () => this.actionJourneyId.set(null)
    });
  }

  canActivate(journey: AutomationJourney): boolean {
    return journey.status === 'Draft' || journey.status === 'Paused';
  }

  canPause(journey: AutomationJourney): boolean {
    return journey.status === 'Active';
  }

  getStatusClass(status: JourneyStatus): string {
    return `status-${status.toLowerCase()}`;
  }
}
