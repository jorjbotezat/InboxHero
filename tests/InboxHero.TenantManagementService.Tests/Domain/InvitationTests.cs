using FluentAssertions;
using InboxHero.TenantManagementService.Domain;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Domain;

public class InvitationTests
{
    [Fact]
    public void IsValid_FreshInvitation_ReturnsTrue()
    {
        // Arrange
        var invitation = new Invitation
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@example.com",
            Roles = new[] { "CampaignManager" },
            Token = "secure-token",
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(72)
        };

        // Act
        var isValid = invitation.IsValid;

        // Assert
        isValid.Should().BeTrue();
        invitation.IsExpired.Should().BeFalse();
        invitation.IsConsumed.Should().BeFalse();
        invitation.IsRevoked.Should().BeFalse();
    }

    [Fact]
    public void IsValid_ExpiredInvitation_ReturnsFalse()
    {
        // Arrange
        var invitation = new Invitation
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@example.com",
            Roles = new[] { "CampaignManager" },
            Token = "secure-token",
            CreatedAt = DateTime.UtcNow.AddHours(-100),
            ExpiresAt = DateTime.UtcNow.AddHours(-1)  // Expired 1 hour ago
        };

        // Act
        var isValid = invitation.IsValid;

        // Assert
        isValid.Should().BeFalse();
        invitation.IsExpired.Should().BeTrue();
        invitation.IsConsumed.Should().BeFalse();
        invitation.IsRevoked.Should().BeFalse();
    }

    [Fact]
    public void IsValid_ConsumedInvitation_ReturnsFalse()
    {
        // Arrange
        var invitation = new Invitation
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@example.com",
            Roles = new[] { "CampaignManager" },
            Token = "secure-token",
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(72),
            ConsumedAt = DateTime.UtcNow.AddHours(-1)  // Already consumed
        };

        // Act
        var isValid = invitation.IsValid;

        // Assert
        isValid.Should().BeFalse();
        invitation.IsExpired.Should().BeFalse();
        invitation.IsConsumed.Should().BeTrue();
        invitation.IsRevoked.Should().BeFalse();
    }

    [Fact]
    public void IsValid_RevokedInvitation_ReturnsFalse()
    {
        // Arrange
        var invitation = new Invitation
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@example.com",
            Roles = new[] { "CampaignManager" },
            Token = "secure-token",
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(72),
            RevokedAt = DateTime.UtcNow.AddHours(-1)  // Revoked
        };

        // Act
        var isValid = invitation.IsValid;

        // Assert
        isValid.Should().BeFalse();
        invitation.IsExpired.Should().BeFalse();
        invitation.IsConsumed.Should().BeFalse();
        invitation.IsRevoked.Should().BeTrue();
    }

    [Fact]
    public void IsExpired_ExpiresAtNow_ReturnsTrue()
    {
        // Arrange - boundary test: exactly at expiry time
        var now = DateTime.UtcNow;
        var invitation = new Invitation
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@example.com",
            Roles = new[] { "CampaignManager" },
            Token = "secure-token",
            CreatedAt = now.AddHours(-72),
            ExpiresAt = now  // Expires exactly now
        };

        // Act
        // Need to wait a tiny bit to ensure UtcNow > ExpiresAt
        System.Threading.Thread.Sleep(10);
        var isExpired = invitation.IsExpired;

        // Assert
        isExpired.Should().BeTrue();
    }

    [Fact]
    public void NewInvitation_HasCorrectExpiryWindow()
    {
        // Arrange
        var createdAt = DateTime.UtcNow;
        var invitation = new Invitation
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@example.com",
            Roles = new[] { "CampaignManager" },
            Token = "secure-token",
            CreatedAt = createdAt,
            ExpiresAt = createdAt.AddHours(72)  // 72-hour TTL
        };

        // Act
        var expiryWindow = invitation.ExpiresAt - invitation.CreatedAt;

        // Assert
        expiryWindow.Should().Be(TimeSpan.FromHours(72));
        invitation.IsValid.Should().BeTrue();
    }

    [Fact]
    public void IsValid_BothConsumedAndRevoked_ReturnsFalse()
    {
        // Arrange - edge case: both flags set (shouldn't happen in practice)
        var invitation = new Invitation
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@example.com",
            Roles = new[] { "CampaignManager" },
            Token = "secure-token",
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(72),
            ConsumedAt = DateTime.UtcNow,
            RevokedAt = DateTime.UtcNow
        };

        // Act
        var isValid = invitation.IsValid;

        // Assert
        isValid.Should().BeFalse();
        invitation.IsConsumed.Should().BeTrue();
        invitation.IsRevoked.Should().BeTrue();
    }

    [Fact]
    public void IsValid_ExpiredAndConsumed_ReturnsFalse()
    {
        // Arrange
        var invitation = new Invitation
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@example.com",
            Roles = new[] { "CampaignManager" },
            Token = "secure-token",
            CreatedAt = DateTime.UtcNow.AddHours(-100),
            ExpiresAt = DateTime.UtcNow.AddHours(-1),
            ConsumedAt = DateTime.UtcNow.AddHours(-2)
        };

        // Act
        var isValid = invitation.IsValid;

        // Assert
        isValid.Should().BeFalse();
        invitation.IsExpired.Should().BeTrue();
        invitation.IsConsumed.Should().BeTrue();
    }
}
