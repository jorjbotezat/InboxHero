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
using InboxHero.TenantManagementService.Features.Invitations.AcceptInvitation;
using InboxHero.TenantManagementService.Features.Invitations.Services;
using InboxHero.TenantManagementService.Infrastructure.Keycloak;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace InboxHero.TenantManagementService.Tests;

public class AcceptInvitationHandlerTests : IDisposable
{
    private readonly InMemoryTestDatabase _database;
    private readonly IInvitationLookup _invitationLookup;
    private readonly IKeycloakService _keycloakService;
    private readonly ILogger<AcceptInvitationHandler> _logger;
    private readonly AcceptInvitationHandler _handler;

    public AcceptInvitationHandlerTests()
    {
        _database = new InMemoryTestDatabase();
        _invitationLookup = Substitute.For<IInvitationLookup>();
        _keycloakService = Substitute.For<IKeycloakService>();
        _logger = Substitute.For<ILogger<AcceptInvitationHandler>>();

        _handler = new AcceptInvitationHandler(
            _database.Context,
            _invitationLookup,
            _keycloakService,
            _logger);
    }

    [Fact]
    public async Task Handle_ShouldThrowBadRequestException_WhenUnauthenticatedAndTokenIsProvided()
    {
        // Arrange
        var command = new AcceptInvitationCommand("some-token", null, null);

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Hosted invitation acceptance requires the hosted completion token only.");
    }

    [Fact]
    public async Task Handle_ShouldThrowBadRequestException_WhenAuthenticatedAndCompletionTokenIsProvided()
    {
        // Arrange
        var command = new AcceptInvitationCommand(null, "completion-token", "user-id");

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Authenticated invitation acceptance requires the original invitation token only.");
    }

    [Fact]
    public async Task Handle_ShouldThrowBadRequestException_WhenUnauthenticatedAndPasswordSetupNotStarted()
    {
        // Arrange
        var completionToken = "completion-token";
        var invitation = Invitation.Create(
            Guid.NewGuid(),
            "test@email.com",
            [InboxHeroRoles.Analyst],
            "token-hash",
            DateTime.UtcNow.AddHours(24));
        // PasswordSetupStartedAt is null

        _invitationLookup.GetInvitationByCompletionTokenAsync(completionToken, Arg.Any<CancellationToken>())
            .Returns(invitation);

        var keycloakUser = new KeycloakUser("user-123", true, new Dictionary<string, string[]>(), [], new JsonObject());
        _keycloakService.GetUserByEmailAsync(invitation.InviteeEmail, Arg.Any<CancellationToken>())
            .Returns(keycloakUser);

        var command = new AcceptInvitationCommand(null, completionToken, null);

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("This invitation requires Keycloak sign-in to accept. Please sign in and try again.");
    }

    [Fact]
    public async Task Handle_ShouldThrowBadRequestException_WhenUnauthenticatedAndPasswordSetupStillRequiredInKeycloak()
    {
        // Arrange
        var completionToken = "completion-token";
        var invitation = Invitation.Create(
            Guid.NewGuid(),
            "test@email.com",
            [InboxHeroRoles.Analyst],
            "token-hash",
            DateTime.UtcNow.AddHours(24));
        invitation.MarkPasswordSetupStarted("completion-token-hash");

        _invitationLookup.GetInvitationByCompletionTokenAsync(completionToken, Arg.Any<CancellationToken>())
            .Returns(invitation);

        var keycloakUser = new KeycloakUser("user-123", true, new Dictionary<string, string[]>(), [], new JsonObject());
        _keycloakService.GetUserByEmailAsync(invitation.InviteeEmail, Arg.Any<CancellationToken>())
            .Returns(keycloakUser);

        _keycloakService.RequiresPasswordSetupAsync(keycloakUser.Id, Arg.Any<CancellationToken>())
            .Returns(true); // Still requires password setup

        var command = new AcceptInvitationCommand(null, completionToken, null);

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Complete the password setup before accepting this invitation.");
    }

    [Fact]
    public async Task Handle_ShouldThrowBadRequestException_WhenAuthenticatedUserDoesNotMatchInvitee()
    {
        // Arrange
        var token = "token";
        var invitation = Invitation.Create(
            Guid.NewGuid(),
            "test@email.com",
            [InboxHeroRoles.Analyst],
            "token-hash",
            DateTime.UtcNow.AddHours(24));

        _invitationLookup.GetInvitationByTokenAsync(token, Arg.Any<CancellationToken>())
            .Returns(invitation);

        // Keycloak user has ID "user-123"
        var keycloakUser = new KeycloakUser("user-123", true, new Dictionary<string, string[]>(), [], new JsonObject());
        _keycloakService.GetUserByEmailAsync(invitation.InviteeEmail, Arg.Any<CancellationToken>())
            .Returns(keycloakUser);

        // Authenticated user ID is different
        var command = new AcceptInvitationCommand(token, null, "different-user-id");

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("The authenticated user does not match the invitation recipient.");
    }

    [Fact]
    public async Task Handle_ShouldCompensateAndThrow_WhenKeycloakAttributeUpdateFails()
    {
        // Arrange
        var token = "token";
        var tenantId = Guid.NewGuid();
        var inviteeEmail = "test@email.com";
        var invitation = Invitation.Create(
            tenantId,
            inviteeEmail,
            [InboxHeroRoles.Analyst],
            "token-hash",
            DateTime.UtcNow.AddHours(24));

        _invitationLookup.GetInvitationByTokenAsync(token, Arg.Any<CancellationToken>())
            .Returns(invitation);

        var keycloakUser = new KeycloakUser("user-123", true, new Dictionary<string, string[]>(), [], new JsonObject());
        _keycloakService.GetUserByEmailAsync(inviteeEmail, Arg.Any<CancellationToken>())
            .Returns(keycloakUser);

        _keycloakService.GetTenantGroupIdAsync(tenantId, Arg.Any<CancellationToken>())
            .Returns("keycloak-group-id");

        _keycloakService.IsUserInGroupAsync("user-123", "keycloak-group-id", Arg.Any<CancellationToken>())
            .Returns(false);

        // Simulating failure when updating membership attributes in Keycloak
        _keycloakService.UpdateMembershipAttributesAsync("user-123", Arg.Any<IReadOnlyCollection<TenantMembership>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("Keycloak API error")));

        var command = new AcceptInvitationCommand(token, null, "user-123");

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Keycloak API error");

        // Verify compensation: user removed from group
        await _keycloakService.Received(1).RemoveUserFromGroupAsync("user-123", "keycloak-group-id", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ShouldSucceedAndAddMembership_WhenValidUnauthenticatedPasswordSetupFlow()
    {
        // Arrange
        var completionToken = "completion-token";
        var tenantId = Guid.NewGuid();
        var inviteeEmail = "test@email.com";
        
        var tenant = Tenant.Create(tenantId, "Test Tenant");
        _database.Context.Tenants.Add(tenant);
        await _database.Context.SaveChangesAsync();

        var invitation = Invitation.Create(
            tenantId,
            inviteeEmail,
            [InboxHeroRoles.Analyst],
            "token-hash",
            DateTime.UtcNow.AddHours(24));
        invitation.MarkPasswordSetupStarted("completion-token-hash");

        _database.Context.Invitations.Add(invitation);
        await _database.Context.SaveChangesAsync();

        _invitationLookup.GetInvitationByCompletionTokenAsync(completionToken, Arg.Any<CancellationToken>())
            .Returns(invitation);
        _invitationLookup.GetInvitationByCompletionTokenForUpdateAsync(completionToken, Arg.Any<CancellationToken>())
            .Returns(invitation);

        var keycloakUser = new KeycloakUser("user-123", true, new Dictionary<string, string[]>(), [], new JsonObject());
        _keycloakService.GetUserByEmailAsync(inviteeEmail, Arg.Any<CancellationToken>())
            .Returns(keycloakUser);

        _keycloakService.RequiresPasswordSetupAsync("user-123", Arg.Any<CancellationToken>())
            .Returns(false); // Password setup completed

        _keycloakService.GetTenantGroupIdAsync(tenantId, Arg.Any<CancellationToken>())
            .Returns("keycloak-group-id");

        _keycloakService.IsUserInGroupAsync("user-123", "keycloak-group-id", Arg.Any<CancellationToken>())
            .Returns(false);

        var command = new AcceptInvitationCommand(null, completionToken, null);

        // Act
        await _handler.Handle(command, CancellationToken.None);

        // Assert
        // Verify Keycloak operations
        await _keycloakService.Received(1).AddUserToGroupAsync("user-123", "keycloak-group-id", Arg.Any<CancellationToken>());
        await _keycloakService.Received(1).UpdateMembershipAttributesAsync(
            "user-123", 
            Arg.Is<IReadOnlyCollection<TenantMembership>>(c => c.Count == 1 && c.First().TenantId == tenantId), 
            Arg.Any<CancellationToken>());

        // Verify Database state
        var savedInvitation = _database.Context.Invitations.Single(i => i.Id == invitation.Id);
        savedInvitation.IsConsumed.Should().BeTrue();

        var membership = _database.Context.TenantMemberships.Single(m => m.TenantId == tenantId && m.UserId == "user-123");
        membership.UserEmail.Should().Be(inviteeEmail);
        membership.Roles.Should().ContainSingle(r => r == InboxHeroRoles.Analyst);
    }

    [Fact]
    public async Task Handle_ShouldSucceedAndUpdateExistingMembership_WhenValidAuthenticatedFlow()
    {
        // Arrange
        var token = "token";
        var tenantId = Guid.NewGuid();
        var inviteeEmail = "test@email.com";
        var userId = "user-123";

        var tenant = Tenant.Create(tenantId, "Test Tenant");
        _database.Context.Tenants.Add(tenant);

        // Add pre-existing membership
        var existingMembership = tenant.AddMembership(userId, inviteeEmail, [InboxHeroRoles.CampaignManager]);
        _database.Context.TenantMemberships.Add(existingMembership);
        await _database.Context.SaveChangesAsync();

        var invitation = Invitation.Create(
            tenantId,
            inviteeEmail,
            [InboxHeroRoles.Analyst, InboxHeroRoles.TenantOwner],
            "token-hash",
            DateTime.UtcNow.AddHours(24));

        _database.Context.Invitations.Add(invitation);
        await _database.Context.SaveChangesAsync();

        _invitationLookup.GetInvitationByTokenAsync(token, Arg.Any<CancellationToken>())
            .Returns(invitation);
        _invitationLookup.GetInvitationByTokenForUpdateAsync(token, Arg.Any<CancellationToken>())
            .Returns(invitation);

        var keycloakUser = new KeycloakUser(userId, true, new Dictionary<string, string[]>(), [], new JsonObject());
        _keycloakService.GetUserByEmailAsync(inviteeEmail, Arg.Any<CancellationToken>())
            .Returns(keycloakUser);

        _keycloakService.GetTenantGroupIdAsync(tenantId, Arg.Any<CancellationToken>())
            .Returns("keycloak-group-id");

        _keycloakService.IsUserInGroupAsync(userId, "keycloak-group-id", Arg.Any<CancellationToken>())
            .Returns(true);

        var command = new AcceptInvitationCommand(token, null, userId);

        // Act
        await _handler.Handle(command, CancellationToken.None);

        // Assert
        // Verify Keycloak operations: since was already in group, shouldn't rollback group, but attributes updated
        await _keycloakService.Received(1).AddUserToGroupAsync(userId, "keycloak-group-id", Arg.Any<CancellationToken>());
        await _keycloakService.Received(1).UpdateMembershipAttributesAsync(
            userId,
            Arg.Is<IReadOnlyCollection<TenantMembership>>(c => c.Count == 1 && c.First().Roles.Contains(InboxHeroRoles.TenantOwner)),
            Arg.Any<CancellationToken>());

        // Verify Database state: membership updated
        var membership = _database.Context.TenantMemberships.Single(m => m.TenantId == tenantId && m.UserId == userId);
        membership.Roles.Should().BeEquivalentTo([InboxHeroRoles.Analyst, InboxHeroRoles.TenantOwner]);
    }

    [Fact]
    public async Task Handle_ShouldRollbackKeycloakAndThrow_WhenDatabaseTransactionFails()
    {
        // Arrange
        var token = "token";
        var tenantId = Guid.NewGuid();
        var inviteeEmail = "test@email.com";
        var userId = "user-123";

        // Do NOT add Tenant to database to trigger NotFoundException inside transaction block.
        
        var invitation = Invitation.Create(
            tenantId,
            inviteeEmail,
            [InboxHeroRoles.Analyst],
            "token-hash",
            DateTime.UtcNow.AddHours(24));

        _invitationLookup.GetInvitationByTokenAsync(token, Arg.Any<CancellationToken>())
            .Returns(invitation);
        _invitationLookup.GetInvitationByTokenForUpdateAsync(token, Arg.Any<CancellationToken>())
            .Returns(invitation);

        var previousAttributes = new Dictionary<string, string[]>
        {
            { "some-attribute", ["value"] }
        };
        var keycloakUser = new KeycloakUser(userId, true, previousAttributes, [], new JsonObject());
        _keycloakService.GetUserByEmailAsync(inviteeEmail, Arg.Any<CancellationToken>())
            .Returns(keycloakUser);

        _keycloakService.GetTenantGroupIdAsync(tenantId, Arg.Any<CancellationToken>())
            .Returns("keycloak-group-id");

        _keycloakService.IsUserInGroupAsync(userId, "keycloak-group-id", Arg.Any<CancellationToken>())
            .Returns(false); // Was not already in group

        var command = new AcceptInvitationCommand(token, null, userId);

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage($"Tenant {tenantId} not found");

        // Verify Rollback Keycloak State:
        // 1. Restore attributes
        await _keycloakService.Received(1).UpdateUserAttributesAsync(userId, previousAttributes, Arg.Any<CancellationToken>());
        // 2. Remove from group (wasAlreadyInGroup was false, so removeGroupMembership is true)
        await _keycloakService.Received(1).RemoveUserFromGroupAsync(userId, "keycloak-group-id", Arg.Any<CancellationToken>());
    }

    public void Dispose()
    {
        _database.Dispose();
    }
}
