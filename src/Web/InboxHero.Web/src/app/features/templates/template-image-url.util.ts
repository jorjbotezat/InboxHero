import { environment } from '../../../environments/environment';

const ABSOLUTE_URL_PATTERN = /^https?:\/\//i;

function trimTrailingSlash(value: string): string {
  return value.endsWith('/') ? value.slice(0, -1) : value;
}

function apiOrigin(apiUrl: string): string {
  if (ABSOLUTE_URL_PATTERN.test(apiUrl)) {
    return new URL(apiUrl).origin;
  }

  return globalThis.location?.origin ?? '';
}

function apiPath(apiUrl: string): string {
  if (ABSOLUTE_URL_PATTERN.test(apiUrl)) {
    return trimTrailingSlash(new URL(apiUrl).pathname);
  }

  return trimTrailingSlash(apiUrl);
}

function apiBaseUrl(apiUrl: string): string {
  return `${apiOrigin(apiUrl)}${apiPath(apiUrl)}`;
}

export function resolveTemplateImageUrl(url: string, apiUrl = environment.apiUrl): string {
  if (!url) {
    return url;
  }

  const origin = apiOrigin(apiUrl);
  const basePath = apiPath(apiUrl);
  const baseUrl = apiBaseUrl(apiUrl);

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

export function normalizeTemplateImageUrls<T>(value: T, apiUrl = environment.apiUrl): T {
  if (typeof value === 'string') {
    return resolveTemplateImageUrl(value, apiUrl) as T;
  }

  if (Array.isArray(value)) {
    return value.map(item => normalizeTemplateImageUrls(item, apiUrl)) as T;
  }

  if (value && typeof value === 'object') {
    return Object.fromEntries(
      Object.entries(value).map(([key, item]) => [key, normalizeTemplateImageUrls(item, apiUrl)])
    ) as T;
  }

  return value;
}
