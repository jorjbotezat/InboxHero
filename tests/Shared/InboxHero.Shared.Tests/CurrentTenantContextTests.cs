using FluentAssertions;
using InboxHero.Shared.Auth;
using InboxHero.Shared.Exceptions;
using InboxHero.Shared.TenantContext;
using Xunit;

namespace InboxHero.Shared.Tests;

public class CurrentTenantContextTests
{
    [Fact]
    public void DefaultContext_HasEmptyGuidAndEmptyRoles()
    {
        // Arrange & Act
        var context = new CurrentTenantContext();

        // Assert
        context.TenantId.Should().Be(Guid.Empty);
        context.Roles.Should().BeEmpty();
    }

    [Fact]
    public void SetTenantId_WithValidGuid_SetsTenantId()
    {
        // Arrange
        var context = new CurrentTenantContext();
        var tenantId = Guid.NewGuid();

        // Act
        context.SetTenantId(tenantId);

        // Assert
        context.TenantId.Should().Be(tenantId);
    }

    [Fact]
    public void SetTenantId_WithGuidEmpty_ThrowsBadRequestException()
    {
        // Arrange
        var context = new CurrentTenantContext();

        // Act
        var act = () => context.SetTenantId(Guid.Empty);

        // Assert
        act.Should().Throw<BadRequestException>()
            .WithMessage("TenantId cannot be empty");
    }

    [Fact]
    public void SetRoles_WithValidList_SetsRoles()
    {
        // Arrange
        var context = new CurrentTenantContext();
        var roles = new[] { InboxHeroRoles.TenantOwner, InboxHeroRoles.CampaignManager };

        // Act
        context.SetRoles(roles);

        // Assert
        context.Roles.Should().BeEquivalentTo(roles);
    }

    [Fact]
    public void SetRoles_WithNull_SetsEmptyList()
    {
        // Arrange
        var context = new CurrentTenantContext();
        context.SetRoles([InboxHeroRoles.TenantOwner]);

        // Act
        context.SetRoles(null!);

        // Assert
        context.Roles.Should().BeEmpty();
    }
}
