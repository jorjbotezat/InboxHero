import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { SegmentsService } from './segments.service';
import {
  Criteria,
  GenerateSegmentCriteriaResponse,
  PreviewSegmentResponse,
  Segment
} from './models/segment.model';

describe('SegmentsService', () => {
  let service: SegmentsService;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), SegmentsService]
    });

    service = TestBed.inject(SegmentsService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('gets paginated segments via GET /segments', () => {
    service.getSegments(2, 25).subscribe(res => {
      expect(res.totalCount).toBe(1);
    });

    const req = httpMock.expectOne(
      r => r.url === '/segments' && r.params.get('page') === '2' && r.params.get('pageSize') === '25'
    );
    expect(req.request.method).toBe('GET');
    req.flush({
      items: [],
      page: 2,
      pageSize: 25,
      totalCount: 1,
      totalPages: 1,
      hasPreviousPage: true,
      hasNextPage: false
    });
  });

  it('gets a single segment via GET /segments/{id}', () => {
    const mockSegment: Segment = {
      id: 'seg-1',
      tenantId: 'tenant-1',
      name: 'VIPs',
      criteria: { field: 'company', operation: 'Equals', value: 'Acme' },
      contactCount: 12,
      createdAt: '2026-01-01T00:00:00Z'
    };

    service.getSegment('seg-1').subscribe(seg => {
      expect(seg).toEqual(mockSegment);
    });

    const req = httpMock.expectOne('/segments/seg-1');
    expect(req.request.method).toBe('GET');
    req.flush(mockSegment);
  });

  it('creates a segment without sourcePrompt via POST /segments', () => {
    const criteria: Criteria = {
      segmentOperation: 'And',
      subCriteria: [{ field: 'email', operation: 'Contains', value: '@acme.com' }]
    };

    service.createSegment({ name: 'Acme', criteria }).subscribe(res => {
      expect(res.id).toBe('seg-new');
    });

    const req = httpMock.expectOne('/segments');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ name: 'Acme', criteria });
    expect('sourcePrompt' in req.request.body).toBe(false);
    req.flush({ id: 'seg-new', name: 'Acme', criteria, contactCount: 0, tenantId: 't1', createdAt: '' });
  });

  it('creates a segment with sourcePrompt via POST /segments', () => {
    const criteria: Criteria = {
      segmentOperation: 'And',
      subCriteria: [{ field: 'company', operation: 'Equals', value: 'Acme' }]
    };

    service.createSegment({ name: 'Acme', criteria, sourcePrompt: 'Contacts at Acme' }).subscribe();

    const req = httpMock.expectOne('/segments');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ name: 'Acme', criteria, sourcePrompt: 'Contacts at Acme' });
    req.flush({ id: 'seg-ai', name: 'Acme', criteria, contactCount: 5, tenantId: 't1', createdAt: '' });
  });

  it('updates a segment via PUT /segments/{id}', () => {
    const criteria: Criteria = {
      segmentOperation: 'Or',
      subCriteria: [{ field: 'company', operation: 'Equals', value: 'Globex' }]
    };

    service
      .updateSegment('seg-1', { name: 'Globex', criteria, sourcePrompt: 'Contacts at Globex' })
      .subscribe(res => {
        expect(res.name).toBe('Globex');
      });

    const req = httpMock.expectOne('/segments/seg-1');
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ name: 'Globex', criteria, sourcePrompt: 'Contacts at Globex' });
    req.flush({ id: 'seg-1', name: 'Globex', criteria, contactCount: 3, tenantId: 't1', createdAt: '' });
  });

  it('deletes a segment via DELETE /segments/{id}', () => {
    service.deleteSegment('seg-1').subscribe();

    const req = httpMock.expectOne('/segments/seg-1');
    expect(req.request.method).toBe('DELETE');
    req.flush(null);
  });

  it('gets segment contacts via GET /segments/{id}/contacts', () => {
    service.getSegmentContacts('seg-1', 1, 15).subscribe(res => {
      expect(res.items.length).toBe(1);
    });

    const req = httpMock.expectOne(
      r => r.url === '/segments/seg-1/contacts' && r.params.get('page') === '1' && r.params.get('pageSize') === '15'
    );
    expect(req.request.method).toBe('GET');
    req.flush({
      items: [{ id: 'c1', email: 'a@acme.com' }],
      page: 1,
      pageSize: 15,
      totalCount: 1,
      totalPages: 1,
      hasPreviousPage: false,
      hasNextPage: false
    });
  });

  it('generates criteria via POST /segments/generate-criteria', () => {
    const mockResponse: GenerateSegmentCriteriaResponse = {
      criteria: {
        segmentOperation: 'And',
        subCriteria: [{ field: 'company', operation: 'Equals', value: 'Acme' }]
      },
      suggestedName: 'Acme Contacts',
      explanation: 'Matches contacts whose company is Acme.',
      previewContactCount: 42,
      resolvedCampaigns: [],
      resolvedCustomFields: [],
      warnings: []
    };

    service.generateCriteria('Contacts at Acme').subscribe(res => {
      expect(res).toEqual(mockResponse);
    });

    const req = httpMock.expectOne('/segments/generate-criteria');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ prompt: 'Contacts at Acme' });
    req.flush(mockResponse);
  });

  it('previews matching contact count via POST /segments/preview', () => {
    const criteria: Criteria = {
      segmentOperation: 'And',
      subCriteria: [{ field: 'company', operation: 'Equals', value: 'Acme' }]
    };
    const mockResponse: PreviewSegmentResponse = { contactCount: 17 };

    service.previewCount(criteria).subscribe(res => {
      expect(res.contactCount).toBe(17);
    });

    const req = httpMock.expectOne('/segments/preview');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ criteria });
    req.flush(mockResponse);
  });
});
