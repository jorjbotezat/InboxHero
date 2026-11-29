using FluentAssertions;
using InboxHero.Shared.Exceptions;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Features.Invitations.RevokeInvitation;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Features;

public sealed class RevokeInvitationHandlerTests
{
    private static TenantManagementDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<TenantManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new TenantManagementDbContext(options);
    }

    [Fact]
    public async Task Handle_ValidRequest_RevokesInvitation()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "invitee@acme.com",
            Roles = ["TenantOwner"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(2)
        };
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var logger = Substitute.For<ILogger<RevokeInvitationHandler>>();
        var handler = new RevokeInvitationHandler(db, logger);

        var command = new RevokeInvitationCommand(invite.Id, tenantId, IsPlatformAdmin: false);
        await handler.Handle(command, CancellationToken.None);

        var updated = await db.Invitations.FindAsync(new object?[] { invite.Id }, TestContext.Current.CancellationToken);
        updated!.IsRevoked.Should().BeTrue();
    }

    [Fact]
    public async Task Handle_CrossTenantRevocation_ThrowsForbiddenException()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "invitee@acme.com",
            Roles = ["TenantOwner"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(2)
        };
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var logger = Substitute.For<ILogger<RevokeInvitationHandler>>();
        var handler = new RevokeInvitationHandler(db, logger);

        var command = new RevokeInvitationCommand(invite.Id, Guid.NewGuid(), IsPlatformAdmin: false);
        var act = () => handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Handle_CrossTenantRevocation_AsPlatformAdmin_Succeeds()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "invitee@acme.com",
            Roles = ["TenantOwner"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(2)
        };
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var logger = Substitute.For<ILogger<RevokeInvitationHandler>>();
        var handler = new RevokeInvitationHandler(db, logger);

        var command = new RevokeInvitationCommand(invite.Id, Guid.NewGuid(), IsPlatformAdmin: true);
        await handler.Handle(command, CancellationToken.None);

        var updated = await db.Invitations.FindAsync(new object?[] { invite.Id }, TestContext.Current.CancellationToken);
        updated!.IsRevoked.Should().BeTrue();
    }
}
