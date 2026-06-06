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
using InboxHero.TenantManagementService.Features.Tenants.RemoveMember;
using InboxHero.TenantManagementService.Infrastructure.Keycloak;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace InboxHero.TenantManagementService.Tests;

public class RemoveMemberHandlerTests : IDisposable
{
    private readonly InMemoryTestDatabase _database;
    private readonly IKeycloakService _keycloakService;
    private readonly ILogger<RemoveMemberHandler> _logger;
    private readonly RemoveMemberHandler _handler;

    public RemoveMemberHandlerTests()
    {
        _database = new InMemoryTestDatabase();
        _keycloakService = Substitute.For<IKeycloakService>();
        _logger = Substitute.For<ILogger<RemoveMemberHandler>>();

        _handler = new RemoveMemberHandler(
            _database.Context,
            _keycloakService,
            _logger);
    }

    [Fact]
    public async Task Handle_ShouldThrowNotFoundException_WhenMembershipDoesNotExist()
    {
        // Arrange
        var command = new RemoveMemberCommand(Guid.NewGuid(), "user-123");

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage("Membership not found");
    }

    [Fact]
    public async Task Handle_ShouldSucceedAndRemoveMember_WhenValidRequest()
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

        _keycloakService.GetTenantGroupIdAsync(tenantId, Arg.Any<CancellationToken>())
            .Returns("keycloak-group-id");

        var command = new RemoveMemberCommand(tenantId, userId);

        // Act
        await _handler.Handle(command, CancellationToken.None);

        // Assert
        // Verify Keycloak removals
        await _keycloakService.Received(1).RemoveUserFromGroupAsync(userId, "keycloak-group-id", Arg.Any<CancellationToken>());
        await _keycloakService.Received(1).UpdateMembershipAttributesAsync(
            userId,
            Arg.Is<IReadOnlyCollection<TenantMembership>>(c => c.Count == 0),
            Arg.Any<CancellationToken>());

        // Verify database state: membership is deleted
        var deletedMembership = _database.Context.TenantMemberships.SingleOrDefault(m => m.TenantId == tenantId && m.UserId == userId);
        deletedMembership.Should().BeNull();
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

        _keycloakService.GetTenantGroupIdAsync(tenantId, Arg.Any<CancellationToken>())
            .Returns("keycloak-group-id");

        _keycloakService.UpdateMembershipAttributesAsync(userId, Arg.Any<IReadOnlyCollection<TenantMembership>>(), Arg.Any<CancellationToken>())
            .Returns(x =>
            {
                _database.Context.Dispose();
                return Task.CompletedTask;
            });

        var command = new RemoveMemberCommand(tenantId, userId);

        // Act & Assert
        var act = () => _handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<Exception>();

        // Verify rollback attributes restored
        await _keycloakService.Received(1).UpdateUserAttributesAsync(userId, previousAttributes, Arg.Any<CancellationToken>());
        // Verify user added back to group because they were removed in Keycloak before DB save failed
        await _keycloakService.Received(1).AddUserToGroupAsync(userId, "keycloak-group-id", Arg.Any<CancellationToken>());
    }

    public void Dispose()
    {
        _database.Dispose();
    }
}
