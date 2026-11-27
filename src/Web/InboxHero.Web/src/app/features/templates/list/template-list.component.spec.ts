import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { MatDialog } from '@angular/material/dialog';
import { TemplateListComponent } from './template-list.component';
import { EmailTemplate } from '../models/template.model';
import { NotificationService } from '../../../shared/services/notification.service';

describe('TemplateListComponent', () => {
  let component: TemplateListComponent;
  let fixture: ComponentFixture<TemplateListComponent>;
  let httpTesting: HttpTestingController;
  let notificationsSpy: {
    success: ReturnType<typeof vi.fn>;
    info: ReturnType<typeof vi.fn>;
    error: ReturnType<typeof vi.fn>;
    warning: ReturnType<typeof vi.fn>;
  };
  let dialogSpy: { open: ReturnType<typeof vi.fn> };

  const mockTemplates: EmailTemplate[] = [
    {
      id: 'template-1',
      tenantId: 'tenant-1',
      name: 'Welcome Draft',
      subject: 'Welcome!',
      description: 'First welcome email',
      isDraft: true,
      isDeleted: false,
      isVisualTemplate: true,
      hasContent: true,
      createdAt: '2026-10-20T10:00:00Z'
    },
    {
      id: 'template-2',
      tenantId: 'tenant-1',
      name: 'Monthly Newsletter',
      subject: 'News',
      description: 'Monthly updates',
      isDraft: false,
      isDeleted: false,
      isVisualTemplate: false,
      hasContent: true,
      publishedAt: '2026-10-21T10:00:00Z',
      createdAt: '2026-10-19T10:00:00Z'
    }
  ];

  beforeEach(async () => {
    notificationsSpy = {
      success: vi.fn(),
      info: vi.fn(),
      error: vi.fn(),
      warning: vi.fn()
    };
    dialogSpy = { open: vi.fn() };

    await TestBed.configureTestingModule({
      imports: [TemplateListComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideNoopAnimations(),
        provideRouter([]),
        { provide: NotificationService, useValue: notificationsSpy },
        { provide: MatDialog, useValue: dialogSpy }
      ]
    }).compileComponents();

    httpTesting = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(TemplateListComponent);
    component = fixture.componentInstance;
  });

  afterEach(() => {
    httpTesting.verify();
  });

  function flushInitialTemplates(): void {
    const req = httpTesting.expectOne(r => r.url === '/templates' && r.params.get('page') === '1');
    expect(req.request.method).toBe('GET');
    req.flush({
      items: mockTemplates,
      page: 1,
      pageSize: 10,
      totalCount: 2,
      totalPages: 1,
      hasPreviousPage: false,
      hasNextPage: false
    });
  }

  it('should load templates on init', () => {
    fixture.detectChanges();
    flushInitialTemplates();

    expect(component.templates().length).toBe(2);
    expect(component.totalItems()).toBe(2);
  });

  it('should publish a draft template directly when it has content', () => {
    fixture.detectChanges();
    flushInitialTemplates();

    const draftTemplate = component.templates()[0];
    expect(draftTemplate.isDraft).toBe(true);

    component.publishTemplate(draftTemplate);

    const publishReq = httpTesting.expectOne('/templates/template-1/publish');
    expect(publishReq.request.method).toBe('POST');
    publishReq.flush(null);

    const updated = component.templates().find(t => t.id === 'template-1');
    expect(updated?.isDraft).toBe(false);
    expect(notificationsSpy.success).toHaveBeenCalledWith(expect.stringMatching(/published/i));
  });

  it('should prompt confirmation when publishing a template without content', () => {
    fixture.detectChanges();
    flushInitialTemplates();

    const emptyTemplate: EmailTemplate = {
      ...mockTemplates[0],
      id: 'template-empty',
      name: 'Empty Template',
      hasContent: false
    };

    // User confirms in dialog
    dialogSpy.open.mockReturnValue({
      afterClosed: () => of(true)
    } as any);

    component.publishTemplate(emptyTemplate);

    expect(dialogSpy.open).toHaveBeenCalled();
    const publishReq = httpTesting.expectOne('/templates/template-empty/publish');
    expect(publishReq.request.method).toBe('POST');
    publishReq.flush(null);
  });

  it('should unpublish a published template after confirmation', () => {
    fixture.detectChanges();
    flushInitialTemplates();

    const publishedTemplate = component.templates()[1];
    expect(publishedTemplate.isDraft).toBe(false);

    dialogSpy.open.mockReturnValue({
      afterClosed: () => of(true)
    } as any);

    component.unpublishTemplate(publishedTemplate);

    expect(dialogSpy.open).toHaveBeenCalled();
    const unpublishReq = httpTesting.expectOne('/templates/template-2/unpublish');
    expect(unpublishReq.request.method).toBe('POST');
    unpublishReq.flush(null);

    const updated = component.templates().find(t => t.id === 'template-2');
    expect(updated?.isDraft).toBe(true);
    expect(notificationsSpy.info).toHaveBeenCalledWith(expect.stringMatching(/reverted to draft/i));
  });
});
