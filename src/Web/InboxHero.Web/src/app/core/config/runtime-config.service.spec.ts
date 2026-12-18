import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { RuntimeConfigService } from './runtime-config.service';

describe('RuntimeConfigService', () => {
  let service: RuntimeConfigService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [RuntimeConfigService]
    });
    service = TestBed.inject(RuntimeConfigService);
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('defaults to compile-time environment values before load() is called', () => {
    expect(service.apiUrl).toBe(environment.apiUrl);
    expect(service.keycloakUrl).toBe(environment.keycloakUrl);
  });

  it('merges non-empty overrides from /assets/config.json', async () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(
        JSON.stringify({
          apiUrl: 'https://api.prod.example.com/api',
          keycloakUrl: 'https://auth.prod.example.com'
        }),
        { status: 200, headers: { 'Content-Type': 'application/json' } }
      )
    );

    await service.load();

    expect(fetchSpy).toHaveBeenCalledWith('/assets/config.json', { cache: 'no-store' });
    expect(service.apiUrl).toBe('https://api.prod.example.com/api');
    expect(service.keycloakUrl).toBe('https://auth.prod.example.com');
  });

  it('preserves environment defaults when /assets/config.json is empty or has blank values', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(
        JSON.stringify({
          apiUrl: '   ',
          keycloakUrl: ''
        }),
        { status: 200, headers: { 'Content-Type': 'application/json' } }
      )
    );

    await service.load();

    expect(service.apiUrl).toBe(environment.apiUrl);
    expect(service.keycloakUrl).toBe(environment.keycloakUrl);
  });

  it('falls back to environment defaults when /assets/config.json returns 404 or fails', async () => {
    vi.spyOn(globalThis, 'fetch').mockRejectedValue(new Error('Network error'));

    await service.load();

    expect(service.apiUrl).toBe(environment.apiUrl);
    expect(service.keycloakUrl).toBe(environment.keycloakUrl);
  });

  it('deduplicates concurrent load() calls to a single fetch', async () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(JSON.stringify({ keycloakUrl: 'https://id.example.com' }), { status: 200 })
    );

    await Promise.all([service.load(), service.load()]);

    expect(fetchSpy).toHaveBeenCalledTimes(1);
    expect(service.keycloakUrl).toBe('https://id.example.com');
  });
});
