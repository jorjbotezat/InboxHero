import { Injectable } from '@angular/core';
import { environment } from '../../../environments/environment';

export interface RuntimeConfig {
  apiUrl: string;
  keycloakUrl: string;
}

interface RuntimeConfigOverrides {
  apiUrl?: unknown;
  keycloakUrl?: unknown;
}

@Injectable({ providedIn: 'root' })
export class RuntimeConfigService {
  private config: RuntimeConfig = {
    apiUrl: environment.apiUrl,
    keycloakUrl: environment.keycloakUrl
  };

  private loadPromise?: Promise<void>;

  get apiUrl(): string {
    return this.config.apiUrl;
  }

  get keycloakUrl(): string {
    return this.config.keycloakUrl;
  }

  load(): Promise<void> {
    this.loadPromise ??= this.fetchAndMerge();
    return this.loadPromise;
  }

  private async fetchAndMerge(): Promise<void> {
    try {
      const response = await fetch('/assets/config.json', { cache: 'no-store' });
      if (!response.ok) {
        return;
      }

      const overrides = (await response.json()) as RuntimeConfigOverrides | null;
      if (!overrides || typeof overrides !== 'object') {
        return;
      }

      const apiUrl = this.readNonEmptyString(overrides.apiUrl);
      const keycloakUrl = this.readNonEmptyString(overrides.keycloakUrl);

      this.config = {
        apiUrl: apiUrl ?? this.config.apiUrl,
        keycloakUrl: keycloakUrl ?? this.config.keycloakUrl
      };
    } catch {
      // Fall back to compile-time environment defaults if /assets/config.json is unavailable.
    }
  }

  private readNonEmptyString(value: unknown): string | undefined {
    if (typeof value !== 'string') {
      return undefined;
    }

    const trimmed = value.trim();
    return trimmed.length > 0 ? trimmed : undefined;
  }
}
