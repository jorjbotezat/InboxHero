import { DOCUMENT } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ThemeService } from './theme.service';

describe('ThemeService', () => {
  const storageKey = 'inboxhero-theme';
  let originalMatchMedia: typeof globalThis.matchMedia;

  const mockMatchMedia = (matches: boolean) => {
    let listener: ((event: MediaQueryListEvent) => void) | undefined;
    const mql = {
      matches,
      media: '(prefers-color-scheme: dark)',
      addEventListener: vi.fn((_event: string, cb: (e: MediaQueryListEvent) => void) => {
        listener = cb;
      }),
      removeEventListener: vi.fn()
    };
    globalThis.matchMedia = vi.fn(() => mql as unknown as MediaQueryList);
    return {
      triggerChange: (nextMatches: boolean) => {
        mql.matches = nextMatches;
        listener?.({ matches: nextMatches } as MediaQueryListEvent);
      }
    };
  };

  beforeEach(() => {
    originalMatchMedia = globalThis.matchMedia;
    localStorage.clear();
    delete document.documentElement.dataset['theme'];
    TestBed.resetTestingModule();
  });

  afterEach(() => {
    globalThis.matchMedia = originalMatchMedia;
    localStorage.clear();
    delete document.documentElement.dataset['theme'];
  });

  it('defaults to system preference and follows OS light/dark changes', () => {
    const media = mockMatchMedia(false);
    const service = TestBed.inject(ThemeService);
    const doc = TestBed.inject(DOCUMENT);

    expect(service.preference()).toBe('system');
    expect(service.resolvedTheme()).toBe('light');
    expect(service.isDark()).toBe(false);
    expect(doc.documentElement.dataset['theme']).toBe('light');

    media.triggerChange(true);

    expect(service.resolvedTheme()).toBe('dark');
    expect(service.isDark()).toBe(true);
    expect(doc.documentElement.dataset['theme']).toBe('dark');
  });

  it('restores saved dark preference from localStorage on startup', () => {
    mockMatchMedia(false);
    localStorage.setItem(storageKey, 'dark');

    const service = TestBed.inject(ThemeService);

    expect(service.preference()).toBe('dark');
    expect(service.resolvedTheme()).toBe('dark');
    expect(service.isDark()).toBe(true);
    expect(document.documentElement.dataset['theme']).toBe('dark');
  });

  it('persists explicit preference and toggles cleanly between light and dark', () => {
    mockMatchMedia(false);
    const service = TestBed.inject(ThemeService);

    service.toggle();
    expect(service.preference()).toBe('dark');
    expect(service.isDark()).toBe(true);
    expect(localStorage.getItem(storageKey)).toBe('dark');
    expect(document.documentElement.dataset['theme']).toBe('dark');

    service.toggle();
    expect(service.preference()).toBe('light');
    expect(service.isDark()).toBe(false);
    expect(localStorage.getItem(storageKey)).toBe('light');
    expect(document.documentElement.dataset['theme']).toBe('light');

    service.setPreference('system');
    expect(service.preference()).toBe('system');
    expect(localStorage.getItem(storageKey)).toBe('system');
  });
});
