using FluentAssertions;
using InboxHero.Shared.Exceptions;
using InboxHero.TenantManagementService.Domain;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Domain;

public sealed class InvitationTests
{
    [Fact]
    public void EnsureCanBeAccepted_WhenValid_DoesNotThrow()
    {
        var invitation = new Invitation
        {
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@test.com",
            Roles = ["TenantOwner"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        };

        var act = () => invitation.EnsureCanBeAccepted();

        act.Should().NotThrow();
        invitation.IsValid.Should().BeTrue();
    }

    [Fact]
    public void EnsureCanBeAccepted_WhenExpired_ThrowsBadRequestException()
    {
        var invitation = new Invitation
        {
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@test.com",
            Roles = ["TenantOwner"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddMinutes(-10)
        };

        var act = () => invitation.EnsureCanBeAccepted();

        act.Should().Throw<BadRequestException>().WithMessage("*expired*");
        invitation.IsExpired.Should().BeTrue();
        invitation.IsValid.Should().BeFalse();
    }

    [Fact]
    public void EnsureCanBeAccepted_WhenConsumed_ThrowsConflictException()
    {
        var invitation = new Invitation
        {
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@test.com",
            Roles = ["TenantOwner"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        };
        invitation.Accept();

        var act = () => invitation.EnsureCanBeAccepted();

        act.Should().Throw<ConflictException>().WithMessage("*accepted*");
        invitation.IsConsumed.Should().BeTrue();
        invitation.IsValid.Should().BeFalse();
    }

    [Fact]
    public void EnsureCanBeAccepted_WhenRevoked_ThrowsBadRequestException()
    {
        var invitation = new Invitation
        {
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@test.com",
            Roles = ["TenantOwner"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        };
        invitation.Revoke();

        var act = () => invitation.EnsureCanBeAccepted();

        act.Should().Throw<BadRequestException>().WithMessage("*revoked*");
        invitation.IsRevoked.Should().BeTrue();
        invitation.IsValid.Should().BeFalse();
    }

    [Fact]
    public void MarkPasswordSetupStarted_WhenValid_SetsFields()
    {
        var invitation = new Invitation
        {
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@test.com",
            Roles = ["TenantOwner"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        };

        invitation.MarkPasswordSetupStarted("completion_hash");

        invitation.HostedSetupCompletionTokenHash.Should().Be("completion_hash");
        invitation.PasswordSetupStartedAt.Should().NotBeNull();
        invitation.PasswordSetupStartedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void MarkPasswordSetupStarted_WhenExpired_ThrowsBadRequestException()
    {
        var invitation = new Invitation
        {
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@test.com",
            Roles = ["TenantOwner"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddMinutes(-5)
        };

        var act = () => invitation.MarkPasswordSetupStarted("completion_hash");

        act.Should().Throw<BadRequestException>().WithMessage("*expired*");
    }

    [Fact]
    public void ResetPasswordSetupStarted_ClearsFields()
    {
        var invitation = new Invitation
        {
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@test.com",
            Roles = ["TenantOwner"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        };
        invitation.MarkPasswordSetupStarted("completion_hash");

        invitation.ResetPasswordSetupStarted();

        invitation.HostedSetupCompletionTokenHash.Should().BeNull();
        invitation.PasswordSetupStartedAt.Should().BeNull();
    }

    [Fact]
    public void Accept_WhenValid_SetsConsumedAndKeycloakCompletedAt()
    {
        var invitation = new Invitation
        {
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@test.com",
            Roles = ["TenantOwner"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        };

        invitation.Accept();

        invitation.ConsumedAt.Should().NotBeNull();
        invitation.KeycloakCompletedAt.Should().NotBeNull();
        invitation.IsConsumed.Should().BeTrue();
    }

    [Fact]
    public void Accept_WhenAlreadyConsumed_ThrowsConflictException()
    {
        var invitation = new Invitation
        {
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@test.com",
            Roles = ["TenantOwner"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        };
        invitation.Accept();

        var act = () => invitation.Accept();

        act.Should().Throw<ConflictException>();
    }

    [Fact]
    public void Revoke_WhenValid_SetsRevokedAt()
    {
        var invitation = new Invitation
        {
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@test.com",
            Roles = ["TenantOwner"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        };

        invitation.Revoke();

        invitation.RevokedAt.Should().NotBeNull();
        invitation.IsRevoked.Should().BeTrue();
    }

    [Fact]
    public void Revoke_WhenAlreadyConsumed_ThrowsConflictException()
    {
        var invitation = new Invitation
        {
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@test.com",
            Roles = ["TenantOwner"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        };
        invitation.Accept();

        var act = () => invitation.Revoke();

        act.Should().Throw<ConflictException>().WithMessage("*accepted*");
    }

    [Fact]
    public void Revoke_WhenAlreadyRevoked_ThrowsConflictException()
    {
        var invitation = new Invitation
        {
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@test.com",
            Roles = ["TenantOwner"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        };
        invitation.Revoke();

        var act = () => invitation.Revoke();

        act.Should().Throw<ConflictException>().WithMessage("*already been revoked*");
    }
}
