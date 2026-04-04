using FluentAssertions;
using InboxHero.Shared.Auth;
using InboxHero.Shared.TenantContext;
using Microsoft.AspNetCore.Authorization;
using NSubstitute;
using Xunit;

namespace InboxHero.Shared.Tests.Auth;

public class TenantRoleHandlerTests
{
    [Fact]
    public async Task HandleRequirementAsync_UserHasRequiredRole_Succeeds()
    {
        // Arrange
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.Roles.Returns(new[] { "CampaignManager", "Analyst" });

        var handler = new TenantRoleHandler(tenantContext);
        var requirement = new TenantRoleRequirement("CampaignManager");
        var authContext = new AuthorizationHandlerContext(
            new[] { requirement },
            null!,
            null);

        // Act
        await handler.HandleAsync(authContext);

        // Assert
        authContext.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleRequirementAsync_UserMissingRole_DoesNotSucceed()
    {
        // Arrange
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.Roles.Returns(new[] { "Analyst" });

        var handler = new TenantRoleHandler(tenantContext);
        var requirement = new TenantRoleRequirement("CampaignManager");
        var authContext = new AuthorizationHandlerContext(
            new[] { requirement },
            null!,
            null);

        // Act
        await handler.HandleAsync(authContext);

        // Assert
        authContext.HasSucceeded.Should().BeFalse();
        authContext.HasFailed.Should().BeFalse();  // Handler doesn't explicitly fail
    }

    [Fact]
    public async Task HandleRequirementAsync_RoleMatchIsCaseInsensitive()
    {
        // Arrange
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.Roles.Returns(new[] { "campaignmanager" });  // lowercase

        var handler = new TenantRoleHandler(tenantContext);
        var requirement = new TenantRoleRequirement("CampaignManager");  // PascalCase
        var authContext = new AuthorizationHandlerContext(
            new[] { requirement },
            null!,
            null);

        // Act
        await handler.HandleAsync(authContext);

        // Assert
        authContext.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleRequirementAsync_WrongTenantRole_DoesNotSucceed()
    {
        // Arrange
        // Simulate user having roles from a different tenant in TenantContext
        // (this scenario would be prevented by TenantMiddleware, but let's test the handler)
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.Roles.Returns(new[] { "TenantOwner" });

        var handler = new TenantRoleHandler(tenantContext);
        var requirement = new TenantRoleRequirement("CampaignManager");
        var authContext = new AuthorizationHandlerContext(
            new[] { requirement },
            null!,
            null);

        // Act
        await handler.HandleAsync(authContext);

        // Assert
        authContext.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task HandleRequirementAsync_EmptyRoles_DoesNotSucceed()
    {
        // Arrange
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.Roles.Returns(Array.Empty<string>());

        var handler = new TenantRoleHandler(tenantContext);
        var requirement = new TenantRoleRequirement("CampaignManager");
        var authContext = new AuthorizationHandlerContext(
            new[] { requirement },
            null!,
            null);

        // Act
        await handler.HandleAsync(authContext);

        // Assert
        authContext.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task HandleRequirementAsync_MultipleRoles_MatchesOneOfThem_Succeeds()
    {
        // Arrange
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.Roles.Returns(new[] { "Analyst", "TemplateDesigner", "Approver" });

        var handler = new TenantRoleHandler(tenantContext);
        var requirement = new TenantRoleRequirement("TemplateDesigner");
        var authContext = new AuthorizationHandlerContext(
            new[] { requirement },
            null!,
            null);

        // Act
        await handler.HandleAsync(authContext);

        // Assert
        authContext.HasSucceeded.Should().BeTrue();
    }
}
