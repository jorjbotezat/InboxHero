using FluentAssertions;
using InboxHero.Shared.Exceptions;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Features.Invitations.AcceptInvitation;
using InboxHero.TenantManagementService.Infrastructure;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using InboxHero.TenantManagementService.Infrastructure.Keycloak;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Features;

public sealed class AcceptInvitationHandlerTests
{
    private static TenantManagementDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<TenantManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new TenantManagementDbContext(options);
    }

    [Fact]
    public async Task Handle_UnauthenticatedWithCompletionToken_AcceptsAndSyncsKeycloak()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var tenant = Tenant.Create(tenantId, "Acme Corp");
        db.Tenants.Add(tenant);

        var rawCompletion = "valid-completion-token";
        var completionHash = InvitationTokenHasher.HashToken(rawCompletion);

        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "invitee@acme.com",
            Roles = ["TenantOwner", "Analyst"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(2)
        };
        invite.MarkPasswordSetupStarted(completionHash);
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var user = new KeycloakUser("u-123", "invitee@acme.com", "invitee@acme.com", true, true, []);
        keycloakService.GetUserByEmailAsync("invitee@acme.com", Arg.Any<CancellationToken>()).Returns(user);
        keycloakService.RequiresPasswordSetupAsync("u-123", Arg.Any<CancellationToken>()).Returns(false);

        var lookup = new InvitationLookup(db);
        var logger = Substitute.For<ILogger<AcceptInvitationHandler>>();

        var handler = new AcceptInvitationHandler(db, lookup, keycloakService, logger);
        var command = new AcceptInvitationCommand(Token: null, CompletionToken: rawCompletion);

        var response = await handler.Handle(command, CancellationToken.None);

        response.Should().NotBeNull();
        response.TenantId.Should().Be(tenantId);
        response.Roles.Should().BeEquivalentTo("TenantOwner", "Analyst");

        var updatedTenant = await db.Tenants.Include(t => t.Memberships).FirstAsync(t => t.Id == tenantId, cancellationToken: TestContext.Current.CancellationToken);
        updatedTenant.Memberships.Should().ContainSingle(m => m.UserId == "u-123" && m.UserEmail == "invitee@acme.com");

        var updatedInvite = await db.Invitations.FindAsync(new object?[] { invite.Id }, TestContext.Current.CancellationToken);
        updatedInvite!.IsConsumed.Should().BeTrue();

        await keycloakService.Received(1).SetUserTenantRolesAsync(
            "u-123",
            tenantId,
            Arg.Is<IEnumerable<string>>(roles => roles != null && roles.SequenceEqual(new[] { "TenantOwner", "Analyst" })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_AuthenticatedWithToken_AcceptsAndSyncsKeycloak()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var tenant = Tenant.Create(tenantId, "Acme Corp");
        db.Tenants.Add(tenant);

        var rawToken = "valid-invite-token";
        var tokenHash = InvitationTokenHasher.HashToken(rawToken);

        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "authuser@acme.com",
            Roles = ["CampaignManager"],
            Token = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(2)
        };
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var user = new KeycloakUser("u-auth", "authuser@acme.com", "authuser@acme.com", true, true, []);
        keycloakService.GetUserByEmailAsync("authuser@acme.com", Arg.Any<CancellationToken>()).Returns(user);

        var lookup = new InvitationLookup(db);
        var logger = Substitute.For<ILogger<AcceptInvitationHandler>>();

        var handler = new AcceptInvitationHandler(db, lookup, keycloakService, logger);
        var command = new AcceptInvitationCommand(Token: rawToken, CompletionToken: null, AuthenticatedUserId: "u-auth");

        var response = await handler.Handle(command, CancellationToken.None);

        response.Should().NotBeNull();
        response.TenantId.Should().Be(tenantId);
        response.Roles.Should().BeEquivalentTo("CampaignManager");

        var updatedTenant = await db.Tenants.Include(t => t.Memberships).FirstAsync(t => t.Id == tenantId, cancellationToken: TestContext.Current.CancellationToken);
        updatedTenant.Memberships.Should().ContainSingle(m => m.UserId == "u-auth");

        await keycloakService.Received(1).SetUserTenantRolesAsync(
            "u-auth",
            tenantId,
            Arg.Is<IEnumerable<string>>(roles => roles != null && roles.SequenceEqual(new[] { "CampaignManager" })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_AuthenticatedUserMismatch_ThrowsBadRequestException()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(Tenant.Create(tenantId, "Acme Corp"));

        var rawToken = "valid-invite-token";
        var tokenHash = InvitationTokenHasher.HashToken(rawToken);

        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "authuser@acme.com",
            Roles = ["CampaignManager"],
            Token = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(2)
        };
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var user = new KeycloakUser("u-auth", "authuser@acme.com", "authuser@acme.com", true, true, []);
        keycloakService.GetUserByEmailAsync("authuser@acme.com", Arg.Any<CancellationToken>()).Returns(user);

        var lookup = new InvitationLookup(db);
        var logger = Substitute.For<ILogger<AcceptInvitationHandler>>();

        var handler = new AcceptInvitationHandler(db, lookup, keycloakService, logger);
        var command = new AcceptInvitationCommand(Token: rawToken, CompletionToken: null, AuthenticatedUserId: "wrong-user-id");

        var act = () => handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*does not match*");
    }

    [Fact]
    public async Task Handle_WhenPasswordSetupNotComplete_ThrowsBadRequestException()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(Tenant.Create(tenantId, "Acme Corp"));

        var rawCompletion = "completion-token";
        var completionHash = InvitationTokenHasher.HashToken(rawCompletion);

        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "invitee@acme.com",
            Roles = ["TenantOwner"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(2)
        };
        invite.MarkPasswordSetupStarted(completionHash);
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var user = new KeycloakUser("u-123", "invitee@acme.com", "invitee@acme.com", true, true, []);
        keycloakService.GetUserByEmailAsync("invitee@acme.com", Arg.Any<CancellationToken>()).Returns(user);
        keycloakService.RequiresPasswordSetupAsync("u-123", Arg.Any<CancellationToken>()).Returns(true); // Still requires password!

        var lookup = new InvitationLookup(db);
        var logger = Substitute.For<ILogger<AcceptInvitationHandler>>();

        var handler = new AcceptInvitationHandler(db, lookup, keycloakService, logger);
        var command = new AcceptInvitationCommand(Token: null, CompletionToken: rawCompletion);

        var act = () => handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*Password setup must be completed*");
    }

    [Fact]
    public async Task Handle_WithCompletionToken_WhenAuthenticatedUserIdDoesNotMatch_ThrowsBadRequestException()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(Tenant.Create(tenantId, "Acme Corp"));

        var rawCompletion = "completion-token";
        var completionHash = InvitationTokenHasher.HashToken(rawCompletion);

        var invite = new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "invitee@acme.com",
            Roles = ["TenantOwner"],
            Token = "token_hash",
            ExpiresAt = DateTime.UtcNow.AddDays(2)
        };
        invite.MarkPasswordSetupStarted(completionHash);
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var user = new KeycloakUser("u-real-invitee", "invitee@acme.com", "invitee@acme.com", true, true, []);
        keycloakService.GetUserByEmailAsync("invitee@acme.com", Arg.Any<CancellationToken>()).Returns(user);

        var lookup = new InvitationLookup(db);
        var logger = Substitute.For<ILogger<AcceptInvitationHandler>>();

        var handler = new AcceptInvitationHandler(db, lookup, keycloakService, logger);
        var command = new AcceptInvitationCommand(Token: null, CompletionToken: rawCompletion, AuthenticatedUserId: "u-attacker-different-id");

        var act = () => handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*Authenticated user does not match*");
    }
}
