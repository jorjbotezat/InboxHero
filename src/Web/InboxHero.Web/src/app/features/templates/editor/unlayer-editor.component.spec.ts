import { Component, Input } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { convertToParamMap, ActivatedRoute } from '@angular/router';
import { OverlayContainer } from '@angular/cdk/overlay';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { EmailEditorModule } from 'angular-email-editor';

import { UnlayerEditorComponent } from './unlayer-editor.component';

@Component({
  selector: 'email-editor',
  standalone: true,
  template: ''
})
class StubEmailEditorComponent {
  @Input() options: unknown;
}

describe('UnlayerEditorComponent', () => {
  let httpTesting: HttpTestingController;
  let overlayContainer: OverlayContainer;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [UnlayerEditorComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideNoopAnimations(),
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: {
              paramMap: convertToParamMap({ id: 'template-1' })
            }
          }
        }
      ]
    })
      .overrideComponent(UnlayerEditorComponent, {
        remove: {
          imports: [EmailEditorModule]
        },
        add: {
          imports: [StubEmailEditorComponent]
        }
      })
      .compileComponents();

    httpTesting = TestBed.inject(HttpTestingController);
    overlayContainer = TestBed.inject(OverlayContainer);
  });

  afterEach(() => {
    httpTesting.verify();
    overlayContainer.ngOnDestroy();
  });

  it('loads template and opens the image library dialog without throwing', async () => {
    const fixture = TestBed.createComponent(UnlayerEditorComponent);
    fixture.detectChanges();

    httpTesting.expectOne('/templates/template-1').flush({
      id: 'template-1',
      tenantId: 'tenant-1',
      name: 'Sample Template',
      isDraft: true,
      isDeleted: false,
      isVisualTemplate: true,
      hasContent: true,
      createdAt: new Date().toISOString()
    });

    httpTesting.expectOne('/templates/template-1/content').flush({
      html: '',
      designJson: undefined
    });
    await fixture.whenStable();

    expect(fixture.componentInstance.template()?.name).toBe('Sample Template');
    expect(fixture.componentInstance.template()?.isDraft).toBeTrue();

    expect(() => fixture.componentInstance.openImageLibrary()).not.toThrow();

    const request = httpTesting.expectOne(req =>
      req.method === 'GET'
      && req.url === '/templates/images'
      && req.params.get('page') === '1'
      && req.params.get('pageSize') === '12');

    request.flush({
      items: [],
      page: 1,
      pageSize: 12,
      totalCount: 0,
      totalPages: 0,
      hasPreviousPage: false,
      hasNextPage: false
    });

    expect(overlayContainer.getContainerElement().textContent).toContain('Image Library');
  });

  it('unpublishes a published template after confirmation', async () => {
    const fixture = TestBed.createComponent(UnlayerEditorComponent);
    fixture.detectChanges();

    httpTesting.expectOne('/templates/template-1').flush({
      id: 'template-1',
      tenantId: 'tenant-1',
      name: 'Sample Template',
      isDraft: false,
      isDeleted: false,
      isVisualTemplate: true,
      hasContent: true,
      createdAt: new Date().toISOString()
    });

    httpTesting.expectOne('/templates/template-1/content').flush({
      html: '<p>Hello</p>',
      designJson: undefined
    });
    await fixture.whenStable();

    expect(fixture.componentInstance.template()?.isDraft).toBeFalse();

    fixture.componentInstance.unpublish();
    fixture.detectChanges();
    await fixture.whenStable();

    const confirmBtn = Array.from(
      overlayContainer.getContainerElement().querySelectorAll('button')
    ).find(b => b.textContent?.includes('Revert to Draft'));
    expect(confirmBtn).toBeTruthy();
    confirmBtn!.click();
    fixture.detectChanges();
    await fixture.whenStable();

    const unpublishReq = httpTesting.expectOne('/templates/template-1/unpublish');
    expect(unpublishReq.request.method).toBe('POST');
    unpublishReq.flush(null);

    expect(fixture.componentInstance.template()?.isDraft).toBeTrue();
  });
});
