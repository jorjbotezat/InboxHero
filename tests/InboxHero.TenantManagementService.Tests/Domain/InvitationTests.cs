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
    public void IsExpired_ExpiresAtInPast_ReturnsTrue()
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
    public void Accept_CalledTwice_ThrowsConflictException()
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
        invitation.Accept();  // First call succeeds

        // Act
        var act = () => invitation.Accept();  // Second call should throw

        // Assert
        act.Should().Throw<ConflictException>()
            .WithMessage("Invitation has already been accepted.");
    }

    [Fact]
    public void Accept_OnExpiredInvitation_ThrowsBadRequestException()
    {
        // Arrange — an expired invitation cannot be accepted; the domain enforces this guard.
        // The "expired AND consumed" combined state is unreachable through the public API,
        // so we test the guard itself rather than the unreachable combined state.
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
        var act = () => invitation.Accept();

        // Assert
        act.Should().Throw<BadRequestException>()
            .WithMessage("Invitation has expired.");
    }
}
