import { TestBed } from '@angular/core/testing';
import { Router, UrlTree } from '@angular/router';
import { RouterTestingModule } from '@angular/router/testing';
import { OidcSecurityService } from 'angular-auth-oidc-client';
import { of, firstValueFrom, Observable } from 'rxjs';
import { tenantSelectorGuard } from './tenant-selector.guard';
import { AuthService, MembershipClaim } from './auth.service';

describe('tenantSelectorGuard', () => {
  let authServiceSpy: {
    hasRole: ReturnType<typeof vi.fn>;
    getMemberships: ReturnType<typeof vi.fn>;
    currentTenantId: ReturnType<typeof vi.fn>;
    setCurrentTenantId: ReturnType<typeof vi.fn>;
  };
  let oidcSpy: {
    isAuthenticated$: Observable<{ isAuthenticated: boolean }>;
  };
  let router: Router;

  const tenantId1 = '08fa3a83-ceec-411c-90f8-fff7b98f27af';
  const tenantId2 = '11111111-2222-3333-4444-555555555555';

  beforeEach(() => {
    authServiceSpy = {
      hasRole: vi.fn(),
      getMemberships: vi.fn(),
      currentTenantId: vi.fn(),
      setCurrentTenantId: vi.fn()
    };

    oidcSpy = {
      isAuthenticated$: of({ isAuthenticated: true })
    };

    TestBed.configureTestingModule({
      imports: [RouterTestingModule],
      providers: [
        { provide: AuthService, useValue: authServiceSpy },
        { provide: OidcSecurityService, useValue: oidcSpy }
      ]
    });

    router = TestBed.inject(Router);
  });

  function runGuard(): Promise<boolean | UrlTree> {
    return TestBed.runInInjectionContext(() => {
      const result = tenantSelectorGuard({} as any, {} as any);
      if (typeof result === 'boolean' || result instanceof UrlTree) {
        return Promise.resolve(result);
      }
      return firstValueFrom(result as any);
    });
  }

  it('should redirect unauthenticated users to /login', async () => {
    oidcSpy.isAuthenticated$ = of({ isAuthenticated: false });

    const result = await runGuard();
    expect(result instanceof UrlTree).toBe(true);
    expect((result as UrlTree).toString()).toBe('/login');
  });

  it('should redirect PlatformAdmin to /select-tenant when no tenant is selected', async () => {
    authServiceSpy.hasRole.mockImplementation((role: string) => role === 'PlatformAdmin');
    authServiceSpy.currentTenantId.mockReturnValue(null);

    const result = await runGuard();
    expect(result instanceof UrlTree).toBe(true);
    expect((result as UrlTree).toString()).toBe('/select-tenant');
  });

  it('should allow PlatformAdmin when active tenant is selected', async () => {
    authServiceSpy.hasRole.mockImplementation((role: string) => role === 'PlatformAdmin');
    authServiceSpy.currentTenantId.mockReturnValue(tenantId1);

    const result = await runGuard();
    expect(result).toBe(true);
  });

  it('should redirect regular user with 0 tenant memberships to /unauthorized', async () => {
    authServiceSpy.hasRole.mockReturnValue(false);
    authServiceSpy.getMemberships.mockReturnValue([]);

    const result = await runGuard();
    expect(result instanceof UrlTree).toBe(true);
    expect((result as UrlTree).toString()).toBe('/unauthorized');
  });

  it('should auto-select tenant and allow access when user has exactly 1 membership', async () => {
    authServiceSpy.hasRole.mockReturnValue(false);
    authServiceSpy.getMemberships.mockReturnValue([
      { tid: tenantId1, roles: ['TenantOwner'] }
    ]);
    authServiceSpy.currentTenantId.mockReturnValue(null);

    const result = await runGuard();
    expect(authServiceSpy.setCurrentTenantId).toHaveBeenCalledWith(tenantId1);
    expect(result).toBe(true);
  });

  it('should redirect to /select-tenant when user has multiple memberships and none is selected', async () => {
    authServiceSpy.hasRole.mockReturnValue(false);
    authServiceSpy.getMemberships.mockReturnValue([
      { tid: tenantId1, roles: ['TenantOwner'] },
      { tid: tenantId2, roles: ['Analyst'] }
    ]);
    authServiceSpy.currentTenantId.mockReturnValue(null);

    const result = await runGuard();
    expect(result instanceof UrlTree).toBe(true);
    expect((result as UrlTree).toString()).toBe('/select-tenant');
  });

  it('should allow access when user has multiple memberships and selected tenant is valid', async () => {
    authServiceSpy.hasRole.mockReturnValue(false);
    authServiceSpy.getMemberships.mockReturnValue([
      { tid: tenantId1, roles: ['TenantOwner'] },
      { tid: tenantId2, roles: ['Analyst'] }
    ]);
    authServiceSpy.currentTenantId.mockReturnValue(tenantId2);

    const result = await runGuard();
    expect(result).toBe(true);
  });

  it('should redirect to /select-tenant if stored tenant is not in user memberships', async () => {
    authServiceSpy.hasRole.mockReturnValue(false);
    authServiceSpy.getMemberships.mockReturnValue([
      { tid: tenantId1, roles: ['TenantOwner'] },
      { tid: tenantId2, roles: ['Analyst'] }
    ]);
    authServiceSpy.currentTenantId.mockReturnValue('some-other-tenant-id');

    const result = await runGuard();
    expect(result instanceof UrlTree).toBe(true);
    expect((result as UrlTree).toString()).toBe('/select-tenant');
  });
});
