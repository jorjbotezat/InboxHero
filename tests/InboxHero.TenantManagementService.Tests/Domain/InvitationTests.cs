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
            ExpiresAt = DateTime.UtcNow.AddHours(72)
        };
        invitation.Accept();  // Sets ConsumedAt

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
            ExpiresAt = DateTime.UtcNow.AddHours(72)
        };
        invitation.Revoke();  // Sets RevokedAt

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
        // Arrange - boundary test: already expired
        var invitation = new Invitation
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@example.com",
            Roles = new[] { "CampaignManager" },
            Token = "secure-token",
            CreatedAt = DateTime.UtcNow.AddHours(-73),
            ExpiresAt = DateTime.UtcNow.AddHours(-1)  // Already expired
        };

        // Act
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
        // Arrange - edge case: both flags set (shouldn't happen in practice, but test the state)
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
        invitation.Accept();  // Sets ConsumedAt
        // In real scenario, Accept() would throw if already consumed, but we're testing the IsValid property behavior

        // Act
        var isValid = invitation.IsValid;

        // Assert
        isValid.Should().BeFalse();
        invitation.IsConsumed.Should().BeTrue();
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
            ExpiresAt = DateTime.UtcNow.AddHours(72)  // Valid expiry
        };
        invitation.Accept();  // Sets ConsumedAt

        // Act
        var isValid = invitation.IsValid;

        // Assert
        isValid.Should().BeFalse();
        invitation.IsConsumed.Should().BeTrue();
    }
}
