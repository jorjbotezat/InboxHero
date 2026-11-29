using FluentAssertions;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Features.Tenants.GetMembers;
using InboxHero.TenantManagementService.Infrastructure;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Features;

public sealed class GetMembersHandlerTests
{
    private static TenantManagementDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<TenantManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new TenantManagementDbContext(options);
    }

    [Fact]
    public async Task Handle_ReturnsMembersAndPendingInvitations()
    {
        using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var tenant = Tenant.Create(tenantId, "Acme Corp");
        tenant.AddMembership("u-1", "user1@acme.com", ["TenantOwner"]);
        tenant.AddMembership("u-2", "user2@acme.com", ["Analyst"]);
        db.Tenants.Add(tenant);

        db.Invitations.Add(new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "pending@acme.com",
            Roles = ["CampaignManager"],
            Token = "pending_token",
            ExpiresAt = DateTime.UtcNow.AddDays(2)
        });

        db.Invitations.Add(new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = "expired@acme.com",
            Roles = ["TemplateDesigner"],
            Token = "expired_token",
            ExpiresAt = DateTime.UtcNow.AddDays(-2)
        });

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var lookup = new InvitationLookup(db);
        var logger = Substitute.For<ILogger<GetMembersHandler>>();

        var handler = new GetMembersHandler(db, lookup, logger);
        var query = new GetMembersQuery(tenantId);

        var response = await handler.Handle(query, CancellationToken.None);

        response.Should().NotBeNull();
        response.Members.Should().HaveCount(2);
        response.Members.Select(m => m.UserEmail).Should().BeEquivalentTo("user1@acme.com", "user2@acme.com");

        response.Invitations.Should().HaveCount(2);
        var pendingInvite = response.Invitations.Single(i => i.InviteeEmail == "pending@acme.com");
        pendingInvite.Status.Should().Be("Pending");

        var expiredInvite = response.Invitations.Single(i => i.InviteeEmail == "expired@acme.com");
        expiredInvite.Status.Should().Be("Expired");
    }
}
