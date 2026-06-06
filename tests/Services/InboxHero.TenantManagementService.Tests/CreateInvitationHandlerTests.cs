using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using InboxHero.Shared.Auth;
using InboxHero.Shared.Exceptions;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Features.Invitations.CreateInvitation;
using InboxHero.TenantManagementService.Infrastructure;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using InboxHero.TenantManagementService.Infrastructure.Keycloak;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace InboxHero.TenantManagementService.Tests;

public class CreateInvitationHandlerTests : IDisposable
{
    private readonly InMemoryTestDatabase _database;
    private readonly IKeycloakService _keycloakService;
    private readonly IOptions<TenantManagementOptions> _options;
    private readonly ILogger<CreateInvitationHandler> _logger;
    private readonly CreateInvitationHandler _handler;

    public CreateInvitationHandlerTests()
    {
        _database = new InMemoryTestDatabase();
        _keycloakService = Substitute.For<IKeycloakService>();
        _logger = Substitute.For<ILogger<CreateInvitationHandler>>();
        
        var optionsValue = new TenantManagementOptions
        {
            FrontendBaseUrl = "https://test.inboxhero.com"
        };
        _options = Microsoft.Extensions.Options.Options.Create(optionsValue);

        _handler = new CreateInvitationHandler(
            _database.Context,
            _keycloakService,
            _options,
            _logger);
    }

    [Fact]
    public async Task Handle_ShouldThrowBadRequestException_WhenRolesIsNull()
    {
        // Arrange
        var command = new CreateInvitationCommand(Guid.NewGuid(), "test@email.com", null!);

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<BadRequestException>().WithMessage("Roles must not be null or empty. Provide at least one role.");
    }

    [Fact]
    public async Task Handle_ShouldThrowBadRequestException_WhenRolesIsEmpty()
    {
        // Arrange
        var command = new CreateInvitationCommand(Guid.NewGuid(), "test@email.com", []);

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<BadRequestException>().WithMessage("Roles must not be null or empty. Provide at least one role.");
    }

    [Fact]
    public async Task Handle_ShouldThrowBadRequestException_WhenContainsInvalidRoles()
    {
        // Arrange
        var command = new CreateInvitationCommand(
            Guid.NewGuid(), 
            "test@email.com", 
            [InboxHeroRoles.TenantOwner, "InvalidRole"]);

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*Invalid roles: InvalidRole*");
    }

    [Fact]
    public async Task Handle_ShouldThrowConflictException_WhenUserIsAlreadyMember()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var email = "member@email.com";
        var tenant = Tenant.Create(tenantId, "Test Tenant");
        _database.Context.Tenants.Add(tenant);
        
        var membership = TenantMembership.Create(tenantId, "user-123", email, [InboxHeroRoles.TenantOwner]);
        _database.Context.TenantMemberships.Add(membership);
        await _database.Context.SaveChangesAsync();

        var command = new CreateInvitationCommand(tenantId, email, [InboxHeroRoles.TenantOwner]);

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<ConflictException>()
            .WithMessage($"User with email {email} is already a member of this tenant.");
    }

    [Fact]
    public async Task Handle_ShouldThrowConflictException_WhenActiveInvitationAlreadyExists()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var email = "invitee@email.com";
        
        // Active invitation
        var invitation = Invitation.Create(
            tenantId,
            email,
            [InboxHeroRoles.CampaignManager],
            "existing-hashed-token",
            DateTime.UtcNow.AddHours(24));
        _database.Context.Invitations.Add(invitation);
        await _database.Context.SaveChangesAsync();

        var command = new CreateInvitationCommand(tenantId, email, [InboxHeroRoles.CampaignManager]);

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<ConflictException>()
            .WithMessage($"An active invitation already exists for {email} in this tenant.");
    }

    [Fact]
    public async Task Handle_ShouldCreateInvitationAndReturnResponse_WhenValidRequest()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var email = "new-invitee@email.com";
        var roles = new[] { InboxHeroRoles.Analyst, InboxHeroRoles.ContactManager };
        var command = new CreateInvitationCommand(tenantId, email, roles);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.InviteeEmail.Should().Be(email);
        result.ExpiresAt.Should().BeAfter(DateTime.UtcNow);
        result.InvitationUrl.Should().StartWith("https://test.inboxhero.com/auth/accept-invitation?token=");

        // Verify keycloak service was called to ensure user exists
        await _keycloakService.Received(1).EnsureUserExistsByEmailAsync(email, Arg.Any<CancellationToken>());

        // Verify invitation is saved in database
        var savedInvitation = _database.Context.Invitations.SingleOrDefault(i => i.Id == result.InvitationId);
        savedInvitation.Should().NotBeNull();
        savedInvitation!.TenantId.Should().Be(tenantId);
        savedInvitation.InviteeEmail.Should().Be(email);
        savedInvitation.Roles.Should().BeEquivalentTo(roles);
        savedInvitation.Token.Should().NotBeNullOrEmpty();
        savedInvitation.ConsumedAt.Should().BeNull();
        savedInvitation.RevokedAt.Should().BeNull();
    }

    public void Dispose()
    {
        _database.Dispose();
    }
}
