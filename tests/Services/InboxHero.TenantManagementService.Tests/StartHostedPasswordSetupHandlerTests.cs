using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using InboxHero.Shared.Auth;
using InboxHero.Shared.Exceptions;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Features.Invitations;
using InboxHero.TenantManagementService.Features.Invitations.Services;
using InboxHero.TenantManagementService.Features.Invitations.StartHostedPasswordSetup;
using InboxHero.TenantManagementService.Infrastructure;
using InboxHero.TenantManagementService.Infrastructure.Keycloak;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace InboxHero.TenantManagementService.Tests;

public class StartHostedPasswordSetupHandlerTests : IDisposable
{
    private readonly InMemoryTestDatabase _database;
    private readonly IInvitationLookup _invitationLookup;
    private readonly IKeycloakService _keycloakService;
    private readonly IOptions<TenantManagementOptions> _options;
    private readonly ILogger<StartHostedPasswordSetupHandler> _logger;
    private readonly StartHostedPasswordSetupHandler _handler;

    public StartHostedPasswordSetupHandlerTests()
    {
        _database = new InMemoryTestDatabase();
        _invitationLookup = Substitute.For<IInvitationLookup>();
        _keycloakService = Substitute.For<IKeycloakService>();
        _logger = Substitute.For<ILogger<StartHostedPasswordSetupHandler>>();

        var optionsValue = new TenantManagementOptions
        {
            FrontendBaseUrl = "https://test.inboxhero.com"
        };
        _options = Microsoft.Extensions.Options.Options.Create(optionsValue);

        _handler = new StartHostedPasswordSetupHandler(
            _database.Context,
            _invitationLookup,
            _keycloakService,
            _options,
            _logger);
    }

    [Fact]
    public async Task Handle_ShouldThrowNotFoundException_WhenInvitationDoesNotExist()
    {
        // Arrange
        var token = "missing-token";
        _invitationLookup.GetInvitationByTokenAsync(token, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<Invitation>(new NotFoundException("Invitation not found")));

        var command = new StartHostedPasswordSetupCommand(token);

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_ShouldThrowBadRequestException_WhenUserAlreadyHasPassword()
    {
        // Arrange
        var token = "token";
        var invitation = Invitation.Create(
            Guid.NewGuid(),
            "existing@email.com",
            [InboxHeroRoles.Analyst],
            "token-hash",
            DateTime.UtcNow.AddHours(24));

        _invitationLookup.GetInvitationByTokenAsync(token, Arg.Any<CancellationToken>())
            .Returns(invitation);

        var keycloakUser = new KeycloakUser("user-123", true, new Dictionary<string, string[]>(), [], new JsonObject());
        _keycloakService.GetUserByEmailAsync(invitation.InviteeEmail, Arg.Any<CancellationToken>())
            .Returns(keycloakUser);

        _keycloakService.RequiresPasswordSetupAsync(keycloakUser.Id, Arg.Any<CancellationToken>())
            .Returns(false); // Does NOT require password setup (already has password)

        var command = new StartHostedPasswordSetupCommand(token);

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("This invited account already has a password. Sign in with Keycloak to accept the invitation.");
    }

    [Fact]
    public async Task Handle_ShouldSucceedAndTriggerEmail_WhenValidRequest()
    {
        // Arrange
        var token = "token";
        var inviteeEmail = "test@email.com";
        var invitation = Invitation.Create(
            Guid.NewGuid(),
            inviteeEmail,
            [InboxHeroRoles.Analyst],
            "token-hash",
            DateTime.UtcNow.AddHours(24));
        _database.Context.Invitations.Add(invitation);
        await _database.Context.SaveChangesAsync();

        _invitationLookup.GetInvitationByTokenAsync(token, Arg.Any<CancellationToken>())
            .Returns(invitation);

        var keycloakUser = new KeycloakUser("user-123", true, new Dictionary<string, string[]>(), ["SOME_ACTION"], new JsonObject());
        _keycloakService.GetUserByEmailAsync(inviteeEmail, Arg.Any<CancellationToken>())
            .Returns(keycloakUser);

        _keycloakService.RequiresPasswordSetupAsync("user-123", Arg.Any<CancellationToken>())
            .Returns(true); // Requires password setup

        var command = new StartHostedPasswordSetupCommand(token);

        // Act
        await _handler.Handle(command, CancellationToken.None);

        // Assert
        // Verify Keycloak state update
        await _keycloakService.Received(1).UpdateUserStateAsync(
            "user-123",
            true,
            Arg.Is<string[]>(actions => actions.Contains("UPDATE_PASSWORD")),
            Arg.Any<CancellationToken>());

        // Verify Keycloak action email sent
        await _keycloakService.Received(1).SendExecuteActionsEmailAsync(
            "user-123",
            "inboxhero-web",
            Arg.Is<string>(url => url.Contains("completionToken=") && url.Contains("complete=true")),
            Arg.Is<string[]>(actions => actions.Length == 1 && actions[0] == "UPDATE_PASSWORD"),
            Arg.Any<CancellationToken>());

        // Verify invitation state in DB updated with PasswordSetupStartedAt and completion token
        var updatedInvitation = _database.Context.Invitations.Single(i => i.Id == invitation.Id);
        updatedInvitation.PasswordSetupStartedAt.Should().NotBeNull();
        updatedInvitation.HostedSetupCompletionTokenHash.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Handle_ShouldRollbackAndThrow_WhenKeycloakUpdateStateFails()
    {
        // Arrange
        var token = "token";
        var inviteeEmail = "test@email.com";
        var invitation = Invitation.Create(
            Guid.NewGuid(),
            inviteeEmail,
            [InboxHeroRoles.Analyst],
            "token-hash",
            DateTime.UtcNow.AddHours(24));
        _database.Context.Invitations.Add(invitation);
        await _database.Context.SaveChangesAsync();

        _invitationLookup.GetInvitationByTokenAsync(token, Arg.Any<CancellationToken>())
            .Returns(invitation);

        // Keycloak user starts as enabled=true and original action list
        var originalActions = new[] { "SOME_ACTION" };
        var keycloakUser = new KeycloakUser("user-123", true, new Dictionary<string, string[]>(), originalActions, new JsonObject());
        _keycloakService.GetUserByEmailAsync(inviteeEmail, Arg.Any<CancellationToken>())
            .Returns(keycloakUser);

        _keycloakService.RequiresPasswordSetupAsync("user-123", Arg.Any<CancellationToken>())
            .Returns(true); // Requires password setup

        // Simulate failure in Keycloak update state
        _keycloakService.UpdateUserStateAsync("user-123", true, Arg.Any<string[]>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("Keycloak API error")));

        var command = new StartHostedPasswordSetupCommand(token);

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<InvalidOperationException>();

        // Verify Rollback Keycloak State: restore user to original status
        await _keycloakService.Received(1).UpdateUserStateAsync("user-123", true, originalActions, Arg.Any<CancellationToken>());

        // Verify Rollback DB State: invitation is reset
        var updatedInvitation = _database.Context.Invitations.Single(i => i.Id == invitation.Id);
        updatedInvitation.PasswordSetupStartedAt.Should().BeNull();
        updatedInvitation.HostedSetupCompletionTokenHash.Should().BeNull();
    }

    public void Dispose()
    {
        _database.Dispose();
    }
}
