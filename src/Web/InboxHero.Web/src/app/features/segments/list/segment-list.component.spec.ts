import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { MatDialog } from '@angular/material/dialog';
import { of } from 'rxjs';
import { SegmentListComponent } from './segment-list.component';
import { SegmentFormDialogComponent } from '../form/segment-form-dialog.component';
import { AuthService } from '../../../core/auth/auth.service';
import { Criteria } from '../models/segment.model';

describe('SegmentListComponent', () => {
  let httpTesting: HttpTestingController;
  let dialogOpenSpy: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    dialogOpenSpy = vi.fn().mockReturnValue({ afterClosed: () => of(null) });

    TestBed.configureTestingModule({
      imports: [SegmentListComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: MatDialog, useValue: { open: dialogOpenSpy } },
        {
          provide: AuthService,
          useValue: {
            getAccessToken: () => 'test-token',
            currentTenantId: () => 'tenant-1'
          }
        }
      ]
    });

    httpTesting = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpTesting.verify();
  });

  function setup() {
    const fixture = TestBed.createComponent(SegmentListComponent);
    fixture.detectChanges();

    httpTesting
      .expectOne(req => req.url === '/segments' && req.params.get('page') === '1' && req.params.get('pageSize') === '10')
      .flush({
        items: [],
        page: 1,
        pageSize: 10,
        totalCount: 0,
        totalPages: 0,
        hasPreviousPage: false,
        hasNextPage: false
      });

    httpTesting
      .expectOne(req => req.url === '/campaigns' && req.params.get('page') === '1' && req.params.get('pageSize') === '100')
      .flush({
        items: [
          {
            id: 'camp-1',
            tenantId: 't1',
            name: 'Autumn Launch',
            templateId: 'tmpl-1',
            segmentId: 'seg-1',
            fromName: 'Team',
            fromEmail: 'team@inboxhero.local',
            subject: 'Autumn',
            status: 'Completed',
            totalRecipients: 10,
            emailsSent: 10,
            emailsFailed: 0,
            createdAt: '2026-10-01T00:00:00Z'
          }
        ],
        page: 1,
        pageSize: 100,
        totalCount: 1,
        totalPages: 1,
        hasPreviousPage: false,
        hasNextPage: false
      });

    return { fixture, component: fixture.componentInstance };
  }

  it('formats nested depth-2 Or sub-groups and engagement criteria cleanly', () => {
    const { component } = setup();

    const criteria: Criteria = {
      segmentOperation: 'And',
      subCriteria: [
        {
          segmentOperation: 'Or',
          subCriteria: [
            { field: 'company', operation: 'Equals', value: 'Acme' },
            { field: 'company', operation: 'Equals', value: 'Globex' }
          ]
        },
        { field: 'customFields.string.country', operation: 'Equals', value: 'Germany' },
        { field: 'id', operation: 'HasOpenedCampaign', value: 'camp-1' },
        { field: 'id', operation: 'HasClickedSpecificLink', value: 'camp-1:link-1' }
      ]
    };

    expect(component.formatCriteria(criteria)).toBe(
      '(company is "Acme" Or company is "Globex") And country is "Germany" And Campaign engagement opened campaign "Autumn Launch" And Campaign engagement clicked specific link in campaign "Autumn Launch (specific link)"'
    );
  });

  it('opens create and edit segment dialogs at 840px width with 95vw maxWidth', () => {
    const { component } = setup();

    component.openCreateDialog();
    expect(dialogOpenSpy).toHaveBeenCalledWith(SegmentFormDialogComponent, {
      width: '840px',
      maxWidth: '95vw',
      data: { segment: null }
    });

    const segment = {
      id: 'seg-1',
      tenantId: 't1',
      name: 'VIPs',
      criteria: { field: 'company', operation: 'Equals' as const, value: 'Acme' },
      contactCount: 4,
      createdAt: '2026-10-01T00:00:00Z'
    };

    component.openEditDialog(segment);
    expect(dialogOpenSpy).toHaveBeenCalledWith(SegmentFormDialogComponent, {
      width: '840px',
      maxWidth: '95vw',
      data: { segment }
    });
  });
});
