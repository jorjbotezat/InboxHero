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
using InboxHero.TenantManagementService.Features.Tenants.UpdateMemberRoles;
using InboxHero.TenantManagementService.Infrastructure.Keycloak;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace InboxHero.TenantManagementService.Tests;

public class UpdateMemberRolesHandlerTests : IDisposable
{
    private readonly InMemoryTestDatabase _database;
    private readonly IKeycloakService _keycloakService;
    private readonly ILogger<UpdateMemberRolesHandler> _logger;
    private readonly UpdateMemberRolesHandler _handler;

    public UpdateMemberRolesHandlerTests()
    {
        _database = new InMemoryTestDatabase();
        _keycloakService = Substitute.For<IKeycloakService>();
        _logger = Substitute.For<ILogger<UpdateMemberRolesHandler>>();

        _handler = new UpdateMemberRolesHandler(
            _database.Context,
            _keycloakService,
            _logger);
    }

    [Fact]
    public async Task Handle_ShouldThrowBadRequestException_WhenRolesIsNull()
    {
        // Arrange
        var command = new UpdateMemberRolesCommand(Guid.NewGuid(), "user-123", null!);

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<BadRequestException>().WithMessage("Roles must not be null or empty. Provide at least one role.");
    }

    [Fact]
    public async Task Handle_ShouldThrowBadRequestException_WhenRolesIsEmpty()
    {
        // Arrange
        var command = new UpdateMemberRolesCommand(Guid.NewGuid(), "user-123", []);

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<BadRequestException>().WithMessage("Roles must not be null or empty. Provide at least one role.");
    }

    [Fact]
    public async Task Handle_ShouldThrowNotFoundException_WhenMembershipDoesNotExist()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var userId = "user-123";
        var command = new UpdateMemberRolesCommand(tenantId, userId, [InboxHeroRoles.CampaignManager]);

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage($"Membership for user {userId} in tenant {tenantId} not found");
    }

    [Fact]
    public async Task Handle_ShouldThrowBadRequestException_WhenContainsInvalidRoles()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var userId = "user-123";
        
        var tenant = Tenant.Create(tenantId, "Test Tenant");
        _database.Context.Tenants.Add(tenant);
        var membership = tenant.AddMembership(userId, "test@email.com", [InboxHeroRoles.Analyst]);
        _database.Context.TenantMemberships.Add(membership);
        await _database.Context.SaveChangesAsync();

        var command = new UpdateMemberRolesCommand(tenantId, userId, [InboxHeroRoles.Analyst, "InvalidRole"]);

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*Invalid roles: InvalidRole*");
    }

    [Fact]
    public async Task Handle_ShouldSucceedAndUpdateRoles_WhenValidRequest()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var userId = "user-123";
        var email = "test@email.com";
        
        var tenant = Tenant.Create(tenantId, "Test Tenant");
        _database.Context.Tenants.Add(tenant);
        
        var membership = tenant.AddMembership(userId, email, [InboxHeroRoles.Analyst]);
        _database.Context.TenantMemberships.Add(membership);
        await _database.Context.SaveChangesAsync();

        var previousAttributes = new Dictionary<string, string[]> { { "attr", ["val"] } };
        var keycloakUser = new KeycloakUser(userId, true, previousAttributes, [], new JsonObject());
        _keycloakService.GetUserByIdAsync(userId, Arg.Any<CancellationToken>())
            .Returns(keycloakUser);

        var newRoles = new[] { InboxHeroRoles.TenantOwner, InboxHeroRoles.CampaignManager };
        var command = new UpdateMemberRolesCommand(tenantId, userId, newRoles);

        // Act
        await _handler.Handle(command, CancellationToken.None);

        // Assert
        // Verify Keycloak updates membership attributes
        await _keycloakService.Received(1).UpdateMembershipAttributesAsync(
            userId,
            Arg.Is<IReadOnlyCollection<TenantMembership>>(c => c.Count == 1 && c.First().Roles.SequenceEqual(newRoles)),
            Arg.Any<CancellationToken>());

        // Verify database state is updated
        var updatedMembership = _database.Context.TenantMemberships.Single(m => m.TenantId == tenantId && m.UserId == userId);
        updatedMembership.Roles.Should().BeEquivalentTo(newRoles);
    }

    [Fact]
    public async Task Handle_ShouldRollbackKeycloakAndThrow_WhenDatabaseSaveFails()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var userId = "user-123";
        var email = "test@email.com";
        
        var tenant = Tenant.Create(tenantId, "Test Tenant");
        _database.Context.Tenants.Add(tenant);
        
        var membership = tenant.AddMembership(userId, email, [InboxHeroRoles.Analyst]);
        _database.Context.TenantMemberships.Add(membership);
        await _database.Context.SaveChangesAsync();

        var previousAttributes = new Dictionary<string, string[]> { { "attr", ["val"] } };
        var keycloakUser = new KeycloakUser(userId, true, previousAttributes, [], new JsonObject());
        _keycloakService.GetUserByIdAsync(userId, Arg.Any<CancellationToken>())
            .Returns(keycloakUser);

        _keycloakService.UpdateMembershipAttributesAsync(userId, Arg.Any<IReadOnlyCollection<TenantMembership>>(), Arg.Any<CancellationToken>())
            .Returns(x =>
            {
                _database.Context.Dispose();
                return Task.CompletedTask;
            });

        var command = new UpdateMemberRolesCommand(tenantId, userId, [InboxHeroRoles.CampaignManager]);

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<Exception>();

        // Verify rollback attributes restored
        await _keycloakService.Received(1).UpdateUserAttributesAsync(userId, previousAttributes, Arg.Any<CancellationToken>());
    }

    public void Dispose()
    {
        _database.Dispose();
    }
}
