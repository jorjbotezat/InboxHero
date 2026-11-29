using FluentAssertions;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Infrastructure;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Infrastructure;

public sealed class InvitationLookupTests
{
    private static TenantManagementDbContext CreateDbContext(string dbName)
    {
        var options = new DbContextOptionsBuilder<TenantManagementDbContext>()
            .UseInMemoryDatabase(databaseName: dbName)
            .Options;
        return new TenantManagementDbContext(options);
    }

    [Fact]
    public async Task GetByTokenHashAsync_WhenExists_ReturnsInvitation()
    {
        using var db = CreateDbContext(Guid.NewGuid().ToString());
        var tokenHash = "abc123hash";
        var invitation = new Invitation
        {
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@example.com",
            Roles = ["TenantOwner"],
            Token = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddHours(24)
        };
        db.Invitations.Add(invitation);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var lookup = new InvitationLookup(db);
        var result = await lookup.GetByTokenHashAsync(tokenHash, TestContext.Current.CancellationToken);

        result.Should().NotBeNull();
        result.Id.Should().Be(invitation.Id);
        result.InviteeEmail.Should().Be("user@example.com");
    }

    [Fact]
    public async Task GetByTokenHashAsync_WhenNotFound_ReturnsNull()
    {
        using var db = CreateDbContext(Guid.NewGuid().ToString());
        var lookup = new InvitationLookup(db);

        var result = await lookup.GetByTokenHashAsync("nonexistent-hash", TestContext.Current.CancellationToken);

        result.Should().BeNull();
    }

    [Fact]
    public async Task GetByCompletionTokenHashAsync_WhenExists_ReturnsInvitation()
    {
        using var db = CreateDbContext(Guid.NewGuid().ToString());
        var completionHash = "completion123hash";
        var invitation = new Invitation
        {
            TenantId = Guid.NewGuid(),
            InviteeEmail = "user@example.com",
            Roles = ["TenantOwner"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddHours(24)
        };
        invitation.MarkPasswordSetupStarted(completionHash);
        db.Invitations.Add(invitation);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var lookup = new InvitationLookup(db);
        var result = await lookup.GetByCompletionTokenHashAsync(completionHash, TestContext.Current.CancellationToken);

        result.Should().NotBeNull();
        result.Id.Should().Be(invitation.Id);
        result.HostedSetupCompletionTokenHash.Should().Be(completionHash);
    }

    [Fact]
    public async Task HasActiveInvitationAsync_ReturnsTrueOnlyForValidNonExpiredNonConsumed()
    {
        using var db = CreateDbContext(Guid.NewGuid().ToString());
        var tenantId = Guid.NewGuid();
        var email = "active@example.com";

        var active = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = email,
            Roles = ["TenantOwner"],
            Token = "active_token",
            ExpiresAt = DateTime.UtcNow.AddHours(24)
        };
        db.Invitations.Add(active);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var lookup = new InvitationLookup(db);

        var hasActive = await lookup.HasActiveInvitationAsync(tenantId, email, TestContext.Current.CancellationToken);
        hasActive.Should().BeTrue();

        var otherTenant = await lookup.HasActiveInvitationAsync(Guid.NewGuid(), email, TestContext.Current.CancellationToken);
        otherTenant.Should().BeFalse();

        var otherEmail = await lookup.HasActiveInvitationAsync(tenantId, "other@example.com", TestContext.Current.CancellationToken);
        otherEmail.Should().BeFalse();
    }

    [Fact]
    public async Task HasActiveInvitationAsync_WhenExpiredOrConsumedOrRevoked_ReturnsFalse()
    {
        using var db = CreateDbContext(Guid.NewGuid().ToString());
        var tenantId = Guid.NewGuid();

        var expired = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "expired@example.com",
            Roles = ["TenantOwner"],
            Token = "expired_token",
            ExpiresAt = DateTime.UtcNow.AddHours(-1)
        };

        var consumed = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "consumed@example.com",
            Roles = ["TenantOwner"],
            Token = "consumed_token",
            ExpiresAt = DateTime.UtcNow.AddHours(1)
        };
        consumed.Accept();

        var revoked = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "revoked@example.com",
            Roles = ["TenantOwner"],
            Token = "revoked_token",
            ExpiresAt = DateTime.UtcNow.AddHours(1)
        };
        revoked.Revoke();

        db.Invitations.AddRange(expired, consumed, revoked);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var lookup = new InvitationLookup(db);

        (await lookup.HasActiveInvitationAsync(tenantId, "expired@example.com", TestContext.Current.CancellationToken)).Should().BeFalse();
        (await lookup.HasActiveInvitationAsync(tenantId, "consumed@example.com", TestContext.Current.CancellationToken)).Should().BeFalse();
        (await lookup.HasActiveInvitationAsync(tenantId, "revoked@example.com", TestContext.Current.CancellationToken)).Should().BeFalse();
    }

    [Fact]
    public async Task GetPendingAndExpiredByTenantIdAsync_ReturnsOnlyUnconsumedAndUnrevoked()
    {
        using var db = CreateDbContext(Guid.NewGuid().ToString());
        var tenantId = Guid.NewGuid();

        var pending = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "pending@example.com",
            Roles = ["TenantOwner"],
            Token = "pending_token",
            ExpiresAt = DateTime.UtcNow.AddHours(10)
        };

        var expired = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "expired@example.com",
            Roles = ["Analyst"],
            Token = "expired_token",
            ExpiresAt = DateTime.UtcNow.AddHours(-5)
        };

        var consumed = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "consumed@example.com",
            Roles = ["TenantOwner"],
            Token = "consumed_token",
            ExpiresAt = DateTime.UtcNow.AddHours(10)
        };
        consumed.Accept();

        db.Invitations.AddRange(pending, expired, consumed);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var lookup = new InvitationLookup(db);
        var results = await lookup.GetPendingAndExpiredByTenantIdAsync(tenantId, TestContext.Current.CancellationToken);

        results.Should().HaveCount(2);
        results.Select(r => r.InviteeEmail).Should().BeEquivalentTo("pending@example.com", "expired@example.com");
    }
}
