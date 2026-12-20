import { DOCUMENT } from '@angular/common';
import { Injectable, computed, inject, signal } from '@angular/core';

export type ThemePreference = 'light' | 'dark' | 'system';
export type ResolvedTheme = 'light' | 'dark';

const THEME_STORAGE_KEY = 'inboxhero-theme';

@Injectable({ providedIn: 'root' })
export class ThemeService {
  private readonly document = inject(DOCUMENT);
  private readonly systemPrefersDark = signal<boolean>(this.readSystemDark());

  readonly preference = signal<ThemePreference>(this.readStoredPreference());
  readonly resolvedTheme = computed<ResolvedTheme>(() => {
    const pref = this.preference();
    if (pref === 'system') {
      return this.systemPrefersDark() ? 'dark' : 'light';
    }
    return pref;
  });
  readonly isDark = computed<boolean>(() => this.resolvedTheme() === 'dark');

  constructor() {
    this.applyTheme();
    this.listenToSystemPreference();
  }

  setPreference(preference: ThemePreference): void {
    this.preference.set(preference);
    this.persistPreference(preference);
    this.applyTheme();
  }

  toggle(): void {
    this.setPreference(this.isDark() ? 'light' : 'dark');
  }

  private applyTheme(): void {
    this.document.documentElement.dataset['theme'] = this.resolvedTheme();
  }

  private readStoredPreference(): ThemePreference {
    try {
      const stored = globalThis.localStorage?.getItem(THEME_STORAGE_KEY);
      if (stored === 'light' || stored === 'dark' || stored === 'system') {
        return stored;
      }
    } catch {
      // Ignore storage access errors (private mode / restricted environments).
    }
    return 'system';
  }

  private persistPreference(preference: ThemePreference): void {
    try {
      globalThis.localStorage?.setItem(THEME_STORAGE_KEY, preference);
    } catch {
      // Ignore storage access errors.
    }
  }

  private readSystemDark(): boolean {
    return typeof globalThis.matchMedia === 'function'
      ? globalThis.matchMedia('(prefers-color-scheme: dark)').matches
      : false;
  }

  private listenToSystemPreference(): void {
    if (typeof globalThis.matchMedia !== 'function') {
      return;
    }
    const mediaQuery = globalThis.matchMedia('(prefers-color-scheme: dark)');
    if (typeof mediaQuery.addEventListener !== 'function') {
      return;
    }
    mediaQuery.addEventListener('change', (event: MediaQueryListEvent) => {
      this.systemPrefersDark.set(event.matches);
      this.applyTheme();
    });
  }
}
