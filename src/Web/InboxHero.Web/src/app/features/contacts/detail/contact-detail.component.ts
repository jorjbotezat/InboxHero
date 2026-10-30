import { Component, OnInit, inject, signal, computed, DestroyRef } from '@angular/core';
import { DatePipe, DecimalPipe, KeyValuePipe } from '@angular/common';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatCardModule } from '@angular/material/card';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatDialog } from '@angular/material/dialog';
import { ContactsService } from '../contacts.service';
import { Contact } from '../models/contact.model';
import {
  CampaignAnalyticsService,
  CampaignSnapshot,
  ContactCampaignEngagement
} from '../../campaigns/analytics/analytics.service';
import { StatCardComponent } from '../../../shared/components/stat-card/stat-card.component';
import { ContactFormDialogComponent } from '../form/contact-form-dialog.component';
import { NotificationService } from '../../../shared/services/notification.service';

export type ContactCampaignFilter = 'all' | 'opened' | 'clicked' | 'unopened';

@Component({
  selector: 'app-contact-detail',
  standalone: true,
  imports: [
    DatePipe,
    DecimalPipe,
    KeyValuePipe,
    RouterLink,
    MatCardModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    StatCardComponent
  ],
  templateUrl: './contact-detail.component.html',
  styleUrl: './contact-detail.component.scss'
})
export class ContactDetailComponent implements OnInit {
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private contactsService = inject(ContactsService);
  private analyticsService = inject(CampaignAnalyticsService);
  private dialog = inject(MatDialog);
  private notifications = inject(NotificationService);
  private destroyRef = inject(DestroyRef);

  contactId = signal('');
  returnUrl = signal<string | null>(null);
  isLoading = signal(false);
  hasError = signal(false);

  readonly backTooltip = computed(() => {
    const url = this.returnUrl();
    if (!url) return 'Back to Contacts';
    if (url.startsWith('/campaigns/')) return 'Back to Campaign';
    if (url.startsWith('/segments/')) return 'Back to Segment';
    return 'Back to Contacts';
  });

  contact = signal<Contact | null>(null);
  campaigns = signal<ContactCampaignEngagement[]>([]);
  campaignFilter = signal<ContactCampaignFilter>('all');
  selectedCampaignId = signal<string | null>(null);

  // Lazy-loaded snapshots keyed by campaignId (loaded only when a campaign is selected)
  campaignSnapshots = signal<Record<string, CampaignSnapshot>>({});
  loadingSnapshotId = signal<string | null>(null);

  readonly selectedSnapshot = computed<CampaignSnapshot | null>(() => {
    const id = this.selectedCampaignId();
    if (!id) return null;
    return this.campaignSnapshots()[id] ?? null;
  });

  readonly filteredCampaigns = computed(() => {
    const list = this.campaigns();
    const filter = this.campaignFilter();
    switch (filter) {
      case 'opened':
        return list.filter(c => c.hasOpened);
      case 'clicked':
        return list.filter(c => c.hasClicked);
      case 'unopened':
        return list.filter(c => !c.hasOpened);
      default:
        return list;
    }
  });

  readonly openedCampaignsCount = computed(() =>
    this.campaigns().filter(c => c.hasOpened).length
  );

  readonly totalOpensCount = computed(() =>
    this.campaigns().reduce((sum, c) => sum + c.openCount, 0)
  );

  readonly clickedCampaignsCount = computed(() =>
    this.campaigns().filter(c => c.hasClicked).length
  );

  readonly totalClicksCount = computed(() =>
    this.campaigns().reduce((sum, c) => sum + c.totalClicks, 0)
  );

  readonly openRateBadge = computed(() => {
    const total = this.campaigns().length;
    if (total <= 0) return '0%';
    return `${Math.round((this.openedCampaignsCount() / total) * 100)}%`;
  });

  readonly clickRateBadge = computed(() => {
    const total = this.campaigns().length;
    if (total <= 0) return '0%';
    return `${Math.round((this.clickedCampaignsCount() / total) * 100)}%`;
  });

  readonly hasCustomFields = computed(() => {
    const fields = this.contact()?.customFields;
    return !!fields && Object.keys(fields).length > 0;
  });

  ngOnInit(): void {
    const queryParamMap$ =
      this.route.queryParamMap ??
      of(this.route.snapshot?.queryParamMap ?? { get: () => null });
    queryParamMap$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(qParams => {
        const rawReturn = qParams.get('returnUrl');
        if (rawReturn && rawReturn.startsWith('/') && !rawReturn.startsWith('//')) {
          this.returnUrl.set(rawReturn);
        } else {
          this.returnUrl.set(null);
        }
      });

    const paramMap$ = this.route.paramMap ?? of(this.route.snapshot.paramMap);
    paramMap$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(params => {
        const id = params.get('id') ?? '';
        this.contactId.set(id);
        this.selectedCampaignId.set(null);
        this.campaignSnapshots.set({});
        if (!id) {
          this.hasError.set(true);
          return;
        }
        this.loadContactActivity(id);
      });
  }

  goBack(): void {
    const target = this.returnUrl();
    if (target) {
      this.router.navigateByUrl(target);
      return;
    }
    this.router.navigate(['/contacts']);
  }

  loadContactActivity(id: string): void {
    this.isLoading.set(true);
    this.hasError.set(false);

    forkJoin({
      contact: this.contactsService.getContact(id).pipe(catchError(() => of(null))),
      campaigns: this.analyticsService.getContactCampaigns(id).pipe(
        catchError(() => of([] as ContactCampaignEngagement[]))
      )
    })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ contact, campaigns }) => {
          if (!contact) {
            this.hasError.set(true);
            this.isLoading.set(false);
            return;
          }

          this.contact.set(contact);
          this.campaigns.set(campaigns);

          const currentSelection = this.selectedCampaignId();
          if (currentSelection && !campaigns.some(c => c.campaignId === currentSelection)) {
            this.selectedCampaignId.set(null);
          }

          this.isLoading.set(false);
        },
        error: () => {
          this.hasError.set(true);
          this.isLoading.set(false);
        }
      });
  }

  toggleCampaignSelection(campaignId: string): void {
    const nextId = this.selectedCampaignId() === campaignId ? null : campaignId;
    this.selectedCampaignId.set(nextId);

    if (nextId && !this.campaignSnapshots()[nextId]) {
      this.loadCampaignSnapshot(nextId);
    }
  }

  private loadCampaignSnapshot(campaignId: string): void {
    this.loadingSnapshotId.set(campaignId);
    this.analyticsService
      .getCampaignSnapshot(campaignId)
      .pipe(
        catchError(() => of(null)),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe(snapshot => {
        if (snapshot) {
          this.campaignSnapshots.update(prev => ({
            ...prev,
            [campaignId]: snapshot
          }));
        }
        if (this.loadingSnapshotId() === campaignId) {
          this.loadingSnapshotId.set(null);
        }
      });
  }

  setFilter(filter: ContactCampaignFilter): void {
    this.campaignFilter.set(filter);
  }

  openEditDialog(): void {
    const current = this.contact();
    if (!current) return;

    const dialogRef = this.dialog.open(ContactFormDialogComponent, {
      width: '540px',
      data: { contact: current }
    });

    dialogRef
      .afterClosed()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(result => {
        if (result) {
          this.loadContactActivity(this.contactId());
          this.notifications.success('Contact updated successfully');
        }
      });
  }

  getContactInitials(contact: Contact | null): string {
    if (!contact) return '?';
    const first = contact.firstName?.charAt(0) || '';
    const last = contact.lastName?.charAt(0) || '';
    return (first + last).toUpperCase() || contact.email.charAt(0).toUpperCase();
  }

  getContactFullName(contact: Contact | null): string {
    if (!contact) return '';
    const fullName = [contact.firstName, contact.lastName].filter(Boolean).join(' ');
    return fullName || contact.email;
  }

  getRoleCompanyText(contact: Contact | null): string {
    if (!contact) return '';
    return [contact.jobTitle, contact.company].filter(Boolean).join(' at ');
  }
}
