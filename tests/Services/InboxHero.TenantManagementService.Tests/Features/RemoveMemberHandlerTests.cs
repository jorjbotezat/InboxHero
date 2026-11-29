using FluentAssertions;
using InboxHero.Shared.Exceptions;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Features.Tenants.RemoveMember;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using InboxHero.TenantManagementService.Infrastructure.Keycloak;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Features;

public sealed class RemoveMemberHandlerTests
{
    private static TenantManagementDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<TenantManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new TenantManagementDbContext(options);
    }

    [Fact]
    public async Task Handle_ValidRequest_RemovesMembershipAndRemovesFromKeycloak()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var tenant = Tenant.Create(tenantId, "Acme Corp");
        tenant.AddMembership("u-1", "user1@acme.com", ["TenantOwner"]);
        tenant.AddMembership("u-2", "user2@acme.com", ["TenantOwner"]);
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var logger = Substitute.For<ILogger<RemoveMemberHandler>>();

        var handler = new RemoveMemberHandler(db, keycloakService, logger);
        var command = new RemoveMemberCommand(tenantId, "u-1");

        await handler.Handle(command, CancellationToken.None);

        var updatedTenant = await db.Tenants.Include(t => t.Memberships).FirstAsync(t => t.Id == tenantId, cancellationToken: TestContext.Current.CancellationToken);
        updatedTenant.Memberships.Should().ContainSingle(m => m.UserId == "u-2");

        await keycloakService.Received(1).RemoveUserFromTenantAsync(
            "u-1",
            tenantId,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_WhenLastTenantOwner_ThrowsBadRequestException()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var tenant = Tenant.Create(tenantId, "Acme Corp");
        tenant.AddMembership("u-1", "user1@acme.com", ["TenantOwner"]);
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var logger = Substitute.For<ILogger<RemoveMemberHandler>>();

        var handler = new RemoveMemberHandler(db, keycloakService, logger);
        var command = new RemoveMemberCommand(tenantId, "u-1");

        var act = () => handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*last Tenant Owner*");
    }

    [Fact]
    public async Task Handle_UserNotMember_ThrowsNotFoundException()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var tenant = Tenant.Create(tenantId, "Acme Corp");
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var logger = Substitute.For<ILogger<RemoveMemberHandler>>();

        var handler = new RemoveMemberHandler(db, keycloakService, logger);
        var command = new RemoveMemberCommand(tenantId, "u-unknown");

        var act = () => handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }
}
