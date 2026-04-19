import { Component } from '@angular/core';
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
class StubEmailEditorComponent {}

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

  it('opens the image library dialog without throwing', async () => {
    const fixture = TestBed.createComponent(UnlayerEditorComponent);
    fixture.detectChanges();

    httpTesting.expectOne('/templates/template-1/content').flush({
      html: '',
      designJson: undefined
    });
    await fixture.whenStable();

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
});
