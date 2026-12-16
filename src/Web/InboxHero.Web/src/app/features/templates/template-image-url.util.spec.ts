import { environment } from '../../../environments/environment';
import { normalizeTemplateImageUrls, resolveTemplateImageUrl } from './template-image-url.util';

describe('template image URL utilities', () => {
  it('resolves relative image paths against the current API base URL', () => {
    expect(resolveTemplateImageUrl('/images/tenant-id/image-id'))
      .toBe(`${environment.apiUrl}/images/tenant-id/image-id`);
  });

  it('rewrites old absolute image URLs to the current API origin', () => {
    expect(resolveTemplateImageUrl('http://localhost:5001/api/images/tenant-id/image-id'))
      .toBe(`${environment.apiUrl}/images/tenant-id/image-id`);
  });

  it('leaves unrelated absolute URLs untouched', () => {
    expect(resolveTemplateImageUrl('https://cdn.example.com/banner.png'))
      .toBe('https://cdn.example.com/banner.png');
  });

  it('normalizes nested image URLs inside saved Unlayer designs', () => {
    expect(normalizeTemplateImageUrls({
      rows: [
        {
          values: {
            src: '/images/tenant-id/image-id'
          }
        }
      ]
    })).toEqual({
      rows: [
        {
          values: {
            src: `${environment.apiUrl}/images/tenant-id/image-id`
          }
        }
      ]
    });
  });

  it('supports an explicit runtime apiUrl override', () => {
    expect(resolveTemplateImageUrl('/images/tenant-id/image-id', 'https://api.prod.example.com/api'))
      .toBe('https://api.prod.example.com/api/images/tenant-id/image-id');
  });
});
