using System.Security.Claims;
using FluentAssertions;
using InboxHero.Shared.Auth;
using InboxHero.Shared.TenantContext;
using Microsoft.AspNetCore.Authorization;
using NSubstitute;
using Xunit;

namespace InboxHero.Shared.Tests;

public class TenantRoleHandlerTests
{
    private readonly ITenantContext _tenantContext = Substitute.For<ITenantContext>();
    private readonly ClaimsPrincipal _user = new(new ClaimsIdentity([new Claim(ClaimTypes.Name, "testuser")], "TestAuth"));

    [Fact]
    public async Task HandleRequirementAsync_WhenUserHasMatchingRole_Succeeds()
    {
        // Arrange
        _tenantContext.Roles.Returns([InboxHeroRoles.TenantOwner]);
        var requirement = new TenantRoleRequirement([InboxHeroRoles.TenantOwner]);
        var authContext = new AuthorizationHandlerContext([requirement], _user, null);
        var handler = new TenantRoleHandler(_tenantContext);

        // Act
        await handler.HandleAsync(authContext);

        // Assert
        authContext.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleRequirementAsync_WhenUserHasMatchingRoleDifferentCasing_Succeeds()
    {
        // Arrange
        _tenantContext.Roles.Returns(["tenantowner"]);
        var requirement = new TenantRoleRequirement([InboxHeroRoles.TenantOwner]);
        var authContext = new AuthorizationHandlerContext([requirement], _user, null);
        var handler = new TenantRoleHandler(_tenantContext);

        // Act
        await handler.HandleAsync(authContext);

        // Assert
        authContext.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleRequirementAsync_WhenUserHasOneOfMultipleRequiredRoles_Succeeds()
    {
        // Arrange
        _tenantContext.Roles.Returns([InboxHeroRoles.CampaignManager]);
        var requirement = new TenantRoleRequirement([InboxHeroRoles.TenantOwner, InboxHeroRoles.CampaignManager]);
        var authContext = new AuthorizationHandlerContext([requirement], _user, null);
        var handler = new TenantRoleHandler(_tenantContext);

        // Act
        await handler.HandleAsync(authContext);

        // Assert
        authContext.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleRequirementAsync_WhenUserLacksRequiredRole_Fails()
    {
        // Arrange
        _tenantContext.Roles.Returns([InboxHeroRoles.Analyst]);
        var requirement = new TenantRoleRequirement([InboxHeroRoles.TenantOwner, InboxHeroRoles.CampaignManager]);
        var authContext = new AuthorizationHandlerContext([requirement], _user, null);
        var handler = new TenantRoleHandler(_tenantContext);

        // Act
        await handler.HandleAsync(authContext);

        // Assert
        authContext.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task HandleRequirementAsync_WhenUserHasPlatformAdminRole_BypassesRequirementAndSucceeds()
    {
        // Arrange
        _tenantContext.Roles.Returns([InboxHeroRoles.PlatformAdmin]);
        var requirement = new TenantRoleRequirement([InboxHeroRoles.TenantOwner]);
        var authContext = new AuthorizationHandlerContext([requirement], _user, null);
        var handler = new TenantRoleHandler(_tenantContext);

        // Act
        await handler.HandleAsync(authContext);

        // Assert
        authContext.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleRequirementAsync_WhenTenantContextRolesIsEmpty_Fails()
    {
        // Arrange
        _tenantContext.Roles.Returns([]);
        var requirement = new TenantRoleRequirement([InboxHeroRoles.TenantOwner]);
        var authContext = new AuthorizationHandlerContext([requirement], _user, null);
        var handler = new TenantRoleHandler(_tenantContext);

        // Act
        await handler.HandleAsync(authContext);

        // Assert
        authContext.HasSucceeded.Should().BeFalse();
    }
}
