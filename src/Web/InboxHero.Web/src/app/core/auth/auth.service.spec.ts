import { TestBed } from '@angular/core/testing';
import { OidcSecurityService, LoginResponse } from 'angular-auth-oidc-client';
import { firstValueFrom, Observable, of } from 'rxjs';
import { AuthService } from './auth.service';

describe('AuthService', () => {
  let service: AuthService;
  let oidcSpy: {
    getAccessToken: ReturnType<typeof vi.fn>;
    getUserData: ReturnType<typeof vi.fn>;
    authorize: ReturnType<typeof vi.fn>;
    logoff: ReturnType<typeof vi.fn>;
    forceRefreshSession: ReturnType<typeof vi.fn>;
    isAuthenticated$: Observable<{ isAuthenticated: boolean }>;
    userData$: Observable<{ userData: Record<string, unknown> }>;
  };

  const tenantId1 = '08fa3a83-ceec-411c-90f8-fff7b98f27af';
  const tenantId2 = '11111111-2222-3333-4444-555555555555';

  function createJwt(payload: Record<string, any>): string {
    const header = btoa(JSON.stringify({ alg: 'HS256', typ: 'JWT' }));
    const body = btoa(JSON.stringify(payload));
    return `${header}.${body}.signature`;
  }

  beforeEach(() => {
    oidcSpy = {
      getAccessToken: vi.fn().mockReturnValue(of('')),
      getUserData: vi.fn(),
      authorize: vi.fn(),
      logoff: vi.fn(),
      forceRefreshSession: vi.fn(),
      isAuthenticated$: of({ isAuthenticated: true }),
      userData$: of({ userData: {} })
    };

    TestBed.configureTestingModule({
      providers: [
        AuthService,
        { provide: OidcSecurityService, useValue: oidcSpy }
      ]
    });

    service = TestBed.inject(AuthService);
    sessionStorage.clear();
  });

  afterEach(() => {
    sessionStorage.clear();
  });

  it('should be created', () => {
    expect(service).toBeTruthy();
  });

  describe('JWT groups parsing and getMemberships', () => {
    it('should parse canonical tenant role paths from access token groups claim', () => {
      const token = createJwt({
        groups: [
          `/tenants/${tenantId1}/TenantOwner`,
          `/tenants/${tenantId1}/CampaignManager`,
          `/tenants/${tenantId2}/Analyst`
        ]
      });

      service.setAccessToken(token);

      const memberships = service.getMemberships();
      expect(memberships.length).toBe(2);

      const m1 = memberships.find(m => m.tid === tenantId1);
      expect(m1).toBeDefined();
      expect(m1?.roles).toEqual(['TenantOwner', 'CampaignManager']);

      const m2 = memberships.find(m => m.tid === tenantId2);
      expect(m2).toBeDefined();
      expect(m2?.roles).toEqual(['Analyst']);
    });

    it('should normalize case-insensitive role names to canonical casing', () => {
      const token = createJwt({
        groups: [
          `/tenants/${tenantId1}/tenantowner`,
          `/tenants/${tenantId1}/templatedesigner`
        ]
      });

      service.setAccessToken(token);

      const memberships = service.getMemberships();
      expect(memberships.length).toBe(1);
      expect(memberships[0].roles).toEqual(['TenantOwner', 'TemplateDesigner']);
    });

    it('should ignore invalid group paths', () => {
      const token = createJwt({
        groups: [
          '/invalid/path',
          '/tenants/not-a-guid/TenantOwner',
          `/tenants/${tenantId1}/UnknownRole`,
          'just-a-string'
        ]
      });

      service.setAccessToken(token);

      const memberships = service.getMemberships();
      expect(memberships.length).toBe(0);
    });

    it('should return empty array when no token or claims exist', () => {
      service.setAccessToken('');
      expect(service.getMemberships()).toEqual([]);
    });
  });

  describe('hasRole', () => {
    it('should return true for PlatformAdmin realm role regardless of current tenant', () => {
      const token = createJwt({
        realm_access: {
          roles: ['PlatformAdmin', 'default-roles-inboxhero']
        }
      });

      service.setAccessToken(token);

      expect(service.hasRole('PlatformAdmin')).toBe(true);
      expect(service.hasRole('platformadmin')).toBe(true);
    });

    it('should return true for tenant-scoped role when tenant is selected', () => {
      const token = createJwt({
        groups: [
          `/tenants/${tenantId1}/TenantOwner`
        ]
      });

      service.setAccessToken(token);
      service.setCurrentTenantId(tenantId1);

      expect(service.hasRole('TenantOwner')).toBe(true);
      expect(service.hasRole('CampaignManager')).toBe(false);
    });

    it('should return false for tenant-scoped role when no tenant is selected', () => {
      const token = createJwt({
        groups: [
          `/tenants/${tenantId1}/TenantOwner`
        ]
      });

      service.setAccessToken(token);
      // No current tenant set

      expect(service.hasRole('TenantOwner')).toBe(false);
    });

    it('should return false for tenant-scoped role when different tenant is selected', () => {
      const token = createJwt({
        groups: [
          `/tenants/${tenantId1}/TenantOwner`
        ]
      });

      service.setAccessToken(token);
      service.setCurrentTenantId(tenantId2);

      expect(service.hasRole('TenantOwner')).toBe(false);
    });
  });

  describe('forceRefresh', () => {
    it('should call forceRefreshSession and update access token on response', async () => {
      const newToken = createJwt({ groups: [`/tenants/${tenantId1}/Analyst`] });
      const loginResponse: LoginResponse = {
        isAuthenticated: true,
        userData: {},
        accessToken: newToken,
        idToken: ''
      };

      oidcSpy.forceRefreshSession.mockReturnValue(of(loginResponse));

      const res = await firstValueFrom(service.forceRefresh());
      expect(res).toEqual(loginResponse);
      expect(service.getAccessToken()).toBe(newToken);
      expect(service.getMemberships()[0].roles).toEqual(['Analyst']);
    });
  });
});
