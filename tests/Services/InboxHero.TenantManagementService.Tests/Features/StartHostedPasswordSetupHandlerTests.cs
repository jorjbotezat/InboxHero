using FluentAssertions;
using InboxHero.Shared.Exceptions;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Features.Invitations.StartHostedPasswordSetup;
using InboxHero.TenantManagementService.Infrastructure;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using InboxHero.TenantManagementService.Infrastructure.Keycloak;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Features;

public sealed class StartHostedPasswordSetupHandlerTests
{
    private static TenantManagementDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<TenantManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new TenantManagementDbContext(options);
    }

    [Fact]
    public async Task Handle_ValidRequest_SetsCompletionHashAndDispatchesEmail()
    {
        using var db = CreateDbContext();
        var rawToken = "raw-invite-token";
        var tokenHash = InvitationTokenHasher.HashToken(rawToken);

        var invite = new Invitation
        {
            TenantId = Guid.NewGuid(),
            InviteeEmail = "invitee@acme.com",
            Roles = ["TenantOwner"],
            Token = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(2)
        };
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var user = new KeycloakUser("u-1", "invitee@acme.com", "invitee@acme.com", true, true, []);
        keycloakService.GetUserByEmailAsync("invitee@acme.com", Arg.Any<CancellationToken>()).Returns(user);
        keycloakService.RequiresPasswordSetupAsync("u-1", Arg.Any<CancellationToken>()).Returns(true);

        var lookup = new InvitationLookup(db);
        var tmOptions = Options.Create(new TenantManagementOptions { FrontendBaseUrl = "https://app.inboxhero.local" });
        var logger = Substitute.For<ILogger<StartHostedPasswordSetupHandler>>();

        var handler = new StartHostedPasswordSetupHandler(db, lookup, keycloakService, tmOptions, logger);
        var command = new StartHostedPasswordSetupCommand(rawToken);

        var response = await handler.Handle(command, CancellationToken.None);

        response.Should().NotBeNull();
        response.Message.Should().Contain("Password setup instructions have been sent to your email.");

        var updated = await db.Invitations.FindAsync(new object?[] { invite.Id }, TestContext.Current.CancellationToken);
        updated.Should().NotBeNull();
        updated.HostedSetupCompletionTokenHash.Should().NotBeNullOrWhiteSpace();
        updated.PasswordSetupStartedAt.Should().NotBeNull();

        await keycloakService.Received(1).SendExecuteActionsEmailAsync(
            "u-1",
            "inboxhero-web",
            Arg.Is<string>(uri => uri != null && uri.Contains("/auth/accept-invitation?completionToken=") && uri.Contains("&complete=true")),
            Arg.Is<IEnumerable<string>>(actions => actions != null && actions.Contains("UPDATE_PASSWORD")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_WhenPasswordAlreadyConfigured_ThrowsBadRequestException()
    {
        using var db = CreateDbContext();
        var rawToken = "raw-invite-token";
        var tokenHash = InvitationTokenHasher.HashToken(rawToken);

        var invite = new Invitation
        {
            TenantId = Guid.NewGuid(),
            InviteeEmail = "invitee@acme.com",
            Roles = ["TenantOwner"],
            Token = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(2)
        };
        db.Invitations.Add(invite);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var user = new KeycloakUser("u-1", "invitee@acme.com", "invitee@acme.com", true, true, []);
        keycloakService.GetUserByEmailAsync("invitee@acme.com", Arg.Any<CancellationToken>()).Returns(user);
        keycloakService.RequiresPasswordSetupAsync("u-1", Arg.Any<CancellationToken>()).Returns(false);

        var lookup = new InvitationLookup(db);
        var tmOptions = Options.Create(new TenantManagementOptions { FrontendBaseUrl = "https://app.inboxhero.local" });
        var logger = Substitute.For<ILogger<StartHostedPasswordSetupHandler>>();

        var handler = new StartHostedPasswordSetupHandler(db, lookup, keycloakService, tmOptions, logger);
        var command = new StartHostedPasswordSetupCommand(rawToken);

        var act = () => handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*already configured their password*");
    }
}
