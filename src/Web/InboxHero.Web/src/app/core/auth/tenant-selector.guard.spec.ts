import { TestBed } from '@angular/core/testing';
import { Router, UrlTree } from '@angular/router';
import { RouterTestingModule } from '@angular/router/testing';
import { OidcSecurityService } from 'angular-auth-oidc-client';
import { of, firstValueFrom } from 'rxjs';
import { tenantSelectorGuard } from './tenant-selector.guard';
import { AuthService, MembershipClaim } from './auth.service';

describe('tenantSelectorGuard', () => {
  let authServiceSpy: jasmine.SpyObj<AuthService>;
  let oidcSpy: jasmine.SpyObj<OidcSecurityService>;
  let router: Router;

  const tenantId1 = '08fa3a83-ceec-411c-90f8-fff7b98f27af';
  const tenantId2 = '11111111-2222-3333-4444-555555555555';

  beforeEach(() => {
    authServiceSpy = jasmine.createSpyObj('AuthService', [
      'hasRole',
      'getMemberships',
      'currentTenantId',
      'setCurrentTenantId'
    ]);

    oidcSpy = jasmine.createSpyObj('OidcSecurityService', [], {
      isAuthenticated$: of({ isAuthenticated: true })
    });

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
    Object.defineProperty(oidcSpy, 'isAuthenticated$', {
      value: of({ isAuthenticated: false })
    });

    const result = await runGuard();
    expect(result instanceof UrlTree).toBeTrue();
    expect((result as UrlTree).toString()).toBe('/login');
  });

  it('should redirect PlatformAdmin to /select-tenant when no tenant is selected', async () => {
    authServiceSpy.hasRole.and.callFake(role => role === 'PlatformAdmin');
    authServiceSpy.currentTenantId.and.returnValue(null);

    const result = await runGuard();
    expect(result instanceof UrlTree).toBeTrue();
    expect((result as UrlTree).toString()).toBe('/select-tenant');
  });

  it('should allow PlatformAdmin when active tenant is selected', async () => {
    authServiceSpy.hasRole.and.callFake(role => role === 'PlatformAdmin');
    authServiceSpy.currentTenantId.and.returnValue(tenantId1);

    const result = await runGuard();
    expect(result).toBeTrue();
  });

  it('should redirect regular user with 0 tenant memberships to /unauthorized', async () => {
    authServiceSpy.hasRole.and.returnValue(false);
    authServiceSpy.getMemberships.and.returnValue([]);

    const result = await runGuard();
    expect(result instanceof UrlTree).toBeTrue();
    expect((result as UrlTree).toString()).toBe('/unauthorized');
  });

  it('should auto-select tenant and allow access when user has exactly 1 membership', async () => {
    authServiceSpy.hasRole.and.returnValue(false);
    authServiceSpy.getMemberships.and.returnValue([
      { tid: tenantId1, roles: ['TenantOwner'] }
    ]);
    authServiceSpy.currentTenantId.and.returnValue(null);

    const result = await runGuard();
    expect(authServiceSpy.setCurrentTenantId).toHaveBeenCalledWith(tenantId1);
    expect(result).toBeTrue();
  });

  it('should redirect to /select-tenant when user has multiple memberships and none is selected', async () => {
    authServiceSpy.hasRole.and.returnValue(false);
    authServiceSpy.getMemberships.and.returnValue([
      { tid: tenantId1, roles: ['TenantOwner'] },
      { tid: tenantId2, roles: ['Analyst'] }
    ]);
    authServiceSpy.currentTenantId.and.returnValue(null);

    const result = await runGuard();
    expect(result instanceof UrlTree).toBeTrue();
    expect((result as UrlTree).toString()).toBe('/select-tenant');
  });

  it('should allow access when user has multiple memberships and selected tenant is valid', async () => {
    authServiceSpy.hasRole.and.returnValue(false);
    authServiceSpy.getMemberships.and.returnValue([
      { tid: tenantId1, roles: ['TenantOwner'] },
      { tid: tenantId2, roles: ['Analyst'] }
    ]);
    authServiceSpy.currentTenantId.and.returnValue(tenantId2);

    const result = await runGuard();
    expect(result).toBeTrue();
  });

  it('should redirect to /select-tenant if stored tenant is not in user memberships', async () => {
    authServiceSpy.hasRole.and.returnValue(false);
    authServiceSpy.getMemberships.and.returnValue([
      { tid: tenantId1, roles: ['TenantOwner'] },
      { tid: tenantId2, roles: ['Analyst'] }
    ]);
    authServiceSpy.currentTenantId.and.returnValue('some-other-tenant-id');

    const result = await runGuard();
    expect(result instanceof UrlTree).toBeTrue();
    expect((result as UrlTree).toString()).toBe('/select-tenant');
  });
});
