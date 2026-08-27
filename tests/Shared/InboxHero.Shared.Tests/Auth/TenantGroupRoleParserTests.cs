using FluentAssertions;
using InboxHero.Shared.Auth;
using Xunit;

namespace InboxHero.Shared.Tests.Auth;

public sealed class TenantGroupRoleParserTests
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Fact]
    public void ExtractRolesForTenant_returns_only_roles_for_active_tenant_and_deduplicates_case_insensitively()
    {
        var roles = TenantGroupRoleParser.ExtractRolesForTenant(
            [
                $"/tenants/{TenantA}/TenantOwner",
                $"/TENANTS/{TenantA}/tenantowner",
                $"/tenants/{TenantA}/CampaignManager",
                $"/tenants/{TenantB}/Analyst"
            ],
            TenantA);

        roles.Should().BeEquivalentTo(["TenantOwner", "CampaignManager"]);
    }

    [Fact]
    public void ExtractRolesForTenant_skips_malformed_unrelated_and_platform_admin_paths()
    {
        var roles = TenantGroupRoleParser.ExtractRolesForTenant(
            [
                $"/tenants/{TenantA}/PlatformAdmin",
                $"/tenants/{TenantA}/UnknownRole",
                $"/tenant/{TenantA}/Analyst",
                $"/tenants/{TenantA}/Analyst/extra",
                $"tenants/{TenantA}/Analyst",
                $"/tenants/{Guid.Empty}/Analyst",
                "/other/path"
            ],
            TenantA);

        roles.Should().BeEmpty();
    }

    [Fact]
    public void ExtractTenantIds_returns_only_tenants_with_valid_assignable_role_groups()
    {
        var tenantIds = TenantGroupRoleParser.ExtractTenantIds(
            [
                $"/tenants/{TenantA}/ContactManager",
                $"/tenants/{TenantA}/contactmanager",
                $"/tenants/{TenantB}/PlatformAdmin",
                $"/tenants/not-a-guid/Analyst",
                "/tenants"
            ]);

        tenantIds.Should().BeEquivalentTo([TenantA]);
    }
}
