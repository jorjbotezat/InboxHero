import { TestBed } from '@angular/core/testing';
import { OidcSecurityService } from 'angular-auth-oidc-client';
import { of } from 'rxjs';
import { AuthService, parseTenantMemberships } from './auth.service';

describe('parseTenantMemberships', () => {
  it('derives memberships from valid tenant role group paths and deduplicates roles', () => {
    const memberships = parseTenantMemberships([
      '/tenants/tenant-a/TenantOwner',
      '/tenants/tenant-a/Analyst',
      '/tenants/tenant-a/TenantOwner',
      '/tenants/tenant-b/ContactManager'
    ]);

    expect(memberships).toEqual([
      { tid: 'tenant-a', roles: ['TenantOwner', 'Analyst'] },
      { tid: 'tenant-b', roles: ['ContactManager'] }
    ]);
  });

  it('ignores malformed, unrelated, and non-tenant-role paths', () => {
    const memberships = parseTenantMemberships([
      '/tenants/tenant-a/PlatformAdmin',
      '/tenants//Analyst',
      '/tenants/tenant-a/UnknownRole',
      '/tenants/tenant-a/Analyst/extra',
      'tenants/tenant-a/Analyst',
      '/other/tenant-a/Analyst',
      '/tenants/tenant-a /Analyst',
      42
    ]);

    expect(memberships).toEqual([]);
  });

  it('returns no memberships when groups is not an array', () => {
    expect(parseTenantMemberships('/tenants/tenant-a/Analyst')).toEqual([]);
  });
});

describe('AuthService role checks', () => {
  let service: AuthService;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        AuthService,
        {
          provide: OidcSecurityService,
          useValue: {
            isAuthenticated$: of({ isAuthenticated: false }),
            getAccessToken: () => of(''),
            getUserData: () => ({ memberships: [{ tid: 'legacy', roles: ['TenantOwner'] }] })
          }
        }
      ]
    });
    service = TestBed.inject(AuthService);
  });

  it('uses access-token groups for tenant roles instead of legacy user data', () => {
    service.setAccessToken(createToken({
      groups: ['/tenants/tenant-a/TenantOwner']
    }));
    service.setCurrentTenantId('tenant-a');

    expect(service.getMemberships()).toEqual([{ tid: 'tenant-a', roles: ['TenantOwner'] }]);
    expect(service.hasRole('TenantOwner')).toBeTrue();
  });

  it('recognizes PlatformAdmin only from realm roles, never a tenant group', () => {
    service.setAccessToken(createToken({
      groups: ['/tenants/tenant-a/PlatformAdmin'],
      realm_access: { roles: [] }
    }));
    service.setCurrentTenantId('tenant-a');

    expect(service.hasRole('PlatformAdmin')).toBeFalse();

    service.setAccessToken(createToken({
      groups: ['/tenants/tenant-a/TenantOwner'],
      realm_access: { roles: ['PlatformAdmin'] }
    }));

    expect(service.hasRole('PlatformAdmin')).toBeTrue();
  });
});

function createToken(claims: object): string {
  const encodedClaims = btoa(JSON.stringify(claims))
    .replace(/\+/g, '-')
    .replace(/\//g, '_')
    .replace(/=+$/, '');
  return `header.${encodedClaims}.signature`;
}
