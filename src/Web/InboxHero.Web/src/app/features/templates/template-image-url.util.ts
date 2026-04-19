import { environment } from '../../../environments/environment';

const ABSOLUTE_URL_PATTERN = /^https?:\/\//i;

function trimTrailingSlash(value: string): string {
  return value.endsWith('/') ? value.slice(0, -1) : value;
}

function apiOrigin(): string {
  if (ABSOLUTE_URL_PATTERN.test(environment.apiUrl)) {
    return new URL(environment.apiUrl).origin;
  }

  return globalThis.location?.origin ?? '';
}

function apiPath(): string {
  if (ABSOLUTE_URL_PATTERN.test(environment.apiUrl)) {
    return trimTrailingSlash(new URL(environment.apiUrl).pathname);
  }

  return trimTrailingSlash(environment.apiUrl);
}

function apiBaseUrl(): string {
  return `${apiOrigin()}${apiPath()}`;
}

export function resolveTemplateImageUrl(url: string): string {
  if (!url) {
    return url;
  }

  const origin = apiOrigin();
  const basePath = apiPath();
  const baseUrl = apiBaseUrl();

  if (ABSOLUTE_URL_PATTERN.test(url)) {
    const absoluteUrl = new URL(url);

    if (absoluteUrl.pathname.startsWith(`${basePath}/images/`)) {
      return `${baseUrl}${absoluteUrl.pathname.slice(basePath.length)}${absoluteUrl.search}${absoluteUrl.hash}`;
    }

    if (absoluteUrl.pathname.startsWith('/images/')) {
      return `${baseUrl}${absoluteUrl.pathname}${absoluteUrl.search}${absoluteUrl.hash}`;
    }

    return url;
  }

  if (url.startsWith(`${basePath}/images/`)) {
    return `${origin}${url}`;
  }

  if (url.startsWith('/images/')) {
    return `${baseUrl}${url}`;
  }

  return url;
}

export function normalizeTemplateImageUrls<T>(value: T): T {
  if (typeof value === 'string') {
    return resolveTemplateImageUrl(value) as T;
  }

  if (Array.isArray(value)) {
    return value.map(item => normalizeTemplateImageUrls(item)) as T;
  }

  if (value && typeof value === 'object') {
    return Object.fromEntries(
      Object.entries(value).map(([key, item]) => [key, normalizeTemplateImageUrls(item)])
    ) as T;
  }

  return value;
}
