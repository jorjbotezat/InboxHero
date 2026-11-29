using FluentAssertions;
using InboxHero.Shared.Exceptions;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Features.Tenants.UpdateMemberRoles;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using InboxHero.TenantManagementService.Infrastructure.Keycloak;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Features;

public sealed class UpdateMemberRolesHandlerTests
{
    private static TenantManagementDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<TenantManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new TenantManagementDbContext(options);
    }

    [Fact]
    public async Task Handle_ValidRequest_UpdatesRolesAndSyncsKeycloak()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var tenant = Tenant.Create(tenantId, "Acme Corp");
        tenant.AddMembership("u-1", "user1@acme.com", ["Analyst"]);
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var logger = Substitute.For<ILogger<UpdateMemberRolesHandler>>();

        var handler = new UpdateMemberRolesHandler(db, keycloakService, logger);
        var command = new UpdateMemberRolesCommand(tenantId, "u-1", ["TenantOwner", "CampaignManager"]);

        var response = await handler.Handle(command, CancellationToken.None);

        response.Should().NotBeNull();
        response.UserId.Should().Be("u-1");
        response.Roles.Should().BeEquivalentTo("TenantOwner", "CampaignManager");

        var updatedTenant = await db.Tenants.Include(t => t.Memberships).FirstAsync(t => t.Id == tenantId, cancellationToken: TestContext.Current.CancellationToken);
        updatedTenant.Memberships.Single(m => m.UserId == "u-1").Roles.Should().BeEquivalentTo("TenantOwner", "CampaignManager");

        await keycloakService.Received(1).SetUserTenantRolesAsync(
            "u-1",
            tenantId,
            Arg.Is<IEnumerable<string>>(roles => roles != null && roles.SequenceEqual(new[] { "TenantOwner", "CampaignManager" })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_InvalidRole_ThrowsBadRequestException()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var tenant = Tenant.Create(tenantId, "Acme Corp");
        tenant.AddMembership("u-1", "user1@acme.com", ["Analyst"]);
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var logger = Substitute.For<ILogger<UpdateMemberRolesHandler>>();

        var handler = new UpdateMemberRolesHandler(db, keycloakService, logger);
        var command = new UpdateMemberRolesCommand(tenantId, "u-1", ["InvalidRole"]);

        var act = () => handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*Invalid role*");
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
        var logger = Substitute.For<ILogger<UpdateMemberRolesHandler>>();

        var handler = new UpdateMemberRolesHandler(db, keycloakService, logger);
        var command = new UpdateMemberRolesCommand(tenantId, "u-nonexistent", ["TenantOwner"]);

        var act = () => handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_WhenRemovingOwnerRoleFromLastOwner_ThrowsBadRequestException()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var tenant = Tenant.Create(tenantId, "Acme Corp");
        tenant.AddMembership("u-1", "user1@acme.com", ["TenantOwner"]);
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var keycloakService = Substitute.For<IKeycloakService>();
        var logger = Substitute.For<ILogger<UpdateMemberRolesHandler>>();

        var handler = new UpdateMemberRolesHandler(db, keycloakService, logger);
        var command = new UpdateMemberRolesCommand(tenantId, "u-1", ["CampaignManager"]);

        var act = () => handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*last owner*");
    }
}
