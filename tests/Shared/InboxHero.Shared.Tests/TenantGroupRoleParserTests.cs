using FluentAssertions;
using InboxHero.Shared.Auth;
using Xunit;

namespace InboxHero.Shared.Tests;

public class TenantGroupRoleParserTests
{
    private static readonly Guid Tenant1 = Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af");
    private static readonly Guid Tenant2 = Guid.Parse("11111111-2222-3333-4444-555555555555");

    [Fact]
    public void ExtractTenantIds_WithValidPaths_ReturnsDistinctTenantGuids()
    {
        // Arrange
        var groups = new[]
        {
            $"/tenants/{Tenant1}/TenantOwner",
            $"/tenants/{Tenant1}/CampaignManager",
            $"/tenants/{Tenant2}/Analyst"
        };

        // Act
        var tenantIds = TenantGroupRoleParser.ExtractTenantIds(groups);

        // Assert
        tenantIds.Should().HaveCount(2)
            .And.Contain(Tenant1)
            .And.Contain(Tenant2);
    }

    [Fact]
    public void ExtractTenantIds_WithMixedAndInvalidPaths_ReturnsOnlyValidGuids()
    {
        // Arrange
        var groups = new[]
        {
            $"/tenants/{Tenant1}/TenantOwner",
            $"/tenants/not-a-guid/TenantOwner",
            $"/other/{Tenant2}/TenantOwner",
            $"/tenants/{Guid.Empty}/TenantOwner",
            $"/tenants/{Tenant2}/InvalidRole",
            "",
            "   ",
            null,
            $"/tenants/{Tenant2}/ContactManager/extra",
            $"tenants/{Tenant2}/ContactManager"
        };

        // Act
        var tenantIds = TenantGroupRoleParser.ExtractTenantIds(groups);

        // Assert
        tenantIds.Should().ContainSingle()
            .Which.Should().Be(Tenant1);
    }

    [Theory]
    [InlineData("/TENANTS")]
    [InlineData("/Tenants")]
    [InlineData("/tenants")]
    public void ExtractTenantIds_WithCaseInsensitiveTenantSegment_ReturnsGuid(string prefix)
    {
        // Arrange
        var groups = new[] { $"{prefix}/{Tenant1}/TenantOwner" };

        // Act
        var tenantIds = TenantGroupRoleParser.ExtractTenantIds(groups);

        // Assert
        tenantIds.Should().ContainSingle().Which.Should().Be(Tenant1);
    }

    [Fact]
    public void ExtractTenantIds_WithNullCollection_ReturnsEmptyList()
    {
        // Act
        var tenantIds = TenantGroupRoleParser.ExtractTenantIds(null!);

        // Assert
        tenantIds.Should().BeEmpty();
    }

    [Fact]
    public void ExtractTenantIds_WithEmptyCollection_ReturnsEmptyList()
    {
        // Act
        var tenantIds = TenantGroupRoleParser.ExtractTenantIds([]);

        // Assert
        tenantIds.Should().BeEmpty();
    }

    [Fact]
    public void ExtractRolesForTenant_WithValidPaths_ReturnsCanonicalRoles()
    {
        // Arrange
        var groups = new[]
        {
            $"/tenants/{Tenant1}/TenantOwner",
            $"/tenants/{Tenant1}/CampaignManager",
            $"/tenants/{Tenant1}/TemplateDesigner",
            $"/tenants/{Tenant1}/ContactManager",
            $"/tenants/{Tenant1}/Analyst"
        };

        // Act
        var roles = TenantGroupRoleParser.ExtractRolesForTenant(groups, Tenant1);

        // Assert
        roles.Should().HaveCount(5)
            .And.Contain(InboxHeroRoles.TenantOwner)
            .And.Contain(InboxHeroRoles.CampaignManager)
            .And.Contain(InboxHeroRoles.TemplateDesigner)
            .And.Contain(InboxHeroRoles.ContactManager)
            .And.Contain(InboxHeroRoles.Analyst);
    }

    [Fact]
    public void ExtractRolesForTenant_CaseInsensitiveRoleMatching_ReturnsCanonicalCasing()
    {
        // Arrange
        var groups = new[]
        {
            $"/tenants/{Tenant1}/tenantowner",
            $"/tenants/{Tenant1}/CAMPAIGNMANAGER",
            $"/tenants/{Tenant1}/temPLATEDESIGNER",
            $"/tenants/{Tenant1}/contactmanager",
            $"/tenants/{Tenant1}/analyst"
        };

        // Act
        var roles = TenantGroupRoleParser.ExtractRolesForTenant(groups, Tenant1);

        // Assert
        roles.Should().BeEquivalentTo([
            InboxHeroRoles.TenantOwner,
            InboxHeroRoles.CampaignManager,
            InboxHeroRoles.TemplateDesigner,
            InboxHeroRoles.ContactManager,
            InboxHeroRoles.Analyst
        ]);
    }

    [Fact]
    public void ExtractRolesForTenant_FiltersBySpecificTenant()
    {
        // Arrange
        var groups = new[]
        {
            $"/tenants/{Tenant1}/TenantOwner",
            $"/tenants/{Tenant1}/CampaignManager",
            $"/tenants/{Tenant2}/TemplateDesigner",
            $"/tenants/{Tenant2}/Analyst"
        };

        // Act
        var rolesForTenant1 = TenantGroupRoleParser.ExtractRolesForTenant(groups, Tenant1);
        var rolesForTenant2 = TenantGroupRoleParser.ExtractRolesForTenant(groups, Tenant2);

        // Assert
        rolesForTenant1.Should().BeEquivalentTo([InboxHeroRoles.TenantOwner, InboxHeroRoles.CampaignManager]);
        rolesForTenant2.Should().BeEquivalentTo([InboxHeroRoles.TemplateDesigner, InboxHeroRoles.Analyst]);
    }

    [Fact]
    public void ExtractRolesForTenant_WithGuidEmpty_ReturnsEmpty()
    {
        // Arrange
        var groups = new[] { $"/tenants/{Tenant1}/TenantOwner" };

        // Act
        var roles = TenantGroupRoleParser.ExtractRolesForTenant(groups, Guid.Empty);

        // Assert
        roles.Should().BeEmpty();
    }

    [Fact]
    public void ExtractRolesForTenant_WithNullCollection_ReturnsEmpty()
    {
        // Act
        var roles = TenantGroupRoleParser.ExtractRolesForTenant(null!, Tenant1);

        // Assert
        roles.Should().BeEmpty();
    }

    [Fact]
    public void ExtractRolesForTenant_WithEmptyCollection_ReturnsEmpty()
    {
        // Act
        var roles = TenantGroupRoleParser.ExtractRolesForTenant([], Tenant1);

        // Assert
        roles.Should().BeEmpty();
    }

    [Fact]
    public void ExtractRolesForTenant_WithDuplicateRoles_ReturnsDeduplicated()
    {
        // Arrange
        var groups = new[]
        {
            $"/tenants/{Tenant1}/TenantOwner",
            $"/tenants/{Tenant1}/TenantOwner",
            $"/tenants/{Tenant1}/tenantowner"
        };

        // Act
        var roles = TenantGroupRoleParser.ExtractRolesForTenant(groups, Tenant1);

        // Assert
        roles.Should().ContainSingle().Which.Should().Be(InboxHeroRoles.TenantOwner);
    }

    [Theory]
    [InlineData("tenantowner", InboxHeroRoles.TenantOwner)]
    [InlineData("CampaignManager", InboxHeroRoles.CampaignManager)]
    [InlineData("PlatformAdmin", null)]
    [InlineData("", null)]
    public void TryNormalizeTenantRole_OnlyAcceptsAssignableTenantRoles(string role, string? expectedRole)
    {
        // Act
        var isValid = TenantGroupRoleParser.TryNormalizeTenantRole(role, out var canonicalRole);

        // Assert
        isValid.Should().Be(expectedRole is not null);
        canonicalRole.Should().Be(expectedRole ?? string.Empty);
    }

    [Theory]
    [InlineData("/tenants")]
    [InlineData("/tenants/")]
    [InlineData("/tenants/08fa3a83-ceec-411c-90f8-fff7b98f27af")]
    [InlineData("/tenants/08fa3a83-ceec-411c-90f8-fff7b98f27af/")]
    [InlineData("/tenants/08fa3a83-ceec-411c-90f8-fff7b98f27af/SuperAdmin")]
    [InlineData("/tenants/08fa3a83-ceec-411c-90f8-fff7b98f27af/PlatformAdmin")]
    [InlineData("tenants/08fa3a83-ceec-411c-90f8-fff7b98f27af/TenantOwner")]
    [InlineData("/tenants/08fa3a83-ceec-411c-90f8-fff7b98f27af/TenantOwner/extra")]
    [InlineData("/groups/08fa3a83-ceec-411c-90f8-fff7b98f27af/TenantOwner")]
    [InlineData("")]
    [InlineData("   ")]
    public void ExtractRolesForTenant_WithInvalidOrNonRolePaths_ReturnsEmpty(string invalidPath)
    {
        // Arrange
        var groups = new[] { invalidPath };

        // Act
        var roles = TenantGroupRoleParser.ExtractRolesForTenant(groups, Tenant1);

        // Assert
        roles.Should().BeEmpty();
    }
}
