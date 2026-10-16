using FluentAssertions;
using InboxHero.Shared.Exceptions;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Domain.Events;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Domain;

public sealed class TenantTests
{
    [Fact]
    public void Create_CreatesTenantWithEvent()
    {
        var tenantId = Guid.NewGuid();
        var tenant = Tenant.Create(tenantId, "Acme Corp");

        tenant.Id.Should().Be(tenantId);
        tenant.Name.Should().Be("Acme Corp");
        tenant.DomainEvents.Should().ContainSingle(e => e is TenantCreatedDomainEvent);
    }

    [Fact]
    public void AddMembership_AddsMembershipToAggregate()
    {
        var tenant = Tenant.Create(Guid.NewGuid(), "Acme Corp");
        var userId = "user-123";
        var email = "admin@acme.com";
        var roles = new[] { "TenantOwner" };

        var membership = tenant.AddMembership(userId, email, roles);

        membership.TenantId.Should().Be(tenant.Id);
        membership.UserId.Should().Be(userId);
        membership.UserEmail.Should().Be(email);
        membership.Roles.Should().BeEquivalentTo(["TenantOwner"]);
        tenant.Memberships.Should().Contain(membership);
    }

    [Fact]
    public void UpdateMembershipRoles_WhenFound_UpdatesRoles()
    {
        var tenant = Tenant.Create(Guid.NewGuid(), "Acme Corp");
        var userId = "user-123";
        tenant.AddMembership(userId, "admin@acme.com", ["Analyst"]);

        var updated = tenant.UpdateMembershipRoles(userId, ["TenantOwner", "CampaignManager"]);

        updated.Roles.Should().BeEquivalentTo(["TenantOwner", "CampaignManager"]);
        tenant.Memberships.Single(m => m.UserId == userId).Roles.Should().BeEquivalentTo(["TenantOwner", "CampaignManager"]);
    }

    [Fact]
    public void UpdateMembershipRoles_WhenNotFound_ThrowsNotFoundException()
    {
        var tenant = Tenant.Create(Guid.NewGuid(), "Acme Corp");

        var act = () => tenant.UpdateMembershipRoles("unknown-user", ["TenantOwner"]);

        act.Should().Throw<NotFoundException>().WithMessage("*not found*");
    }

    [Fact]
    public void RemoveMembership_WhenMultipleOwners_RemovesMembership()
    {
        var tenant = Tenant.Create(Guid.NewGuid(), "Acme Corp");
        var userId1 = "user-123";
        var userId2 = "user-456";
        tenant.AddMembership(userId1, "admin@acme.com", ["TenantOwner"]);
        tenant.AddMembership(userId2, "admin2@acme.com", ["TenantOwner"]);

        tenant.Memberships.Should().HaveCount(2);

        var removed = tenant.RemoveMembership(userId1);

        removed.UserId.Should().Be(userId1);
        tenant.Memberships.Should().ContainSingle(m => m.UserId == userId2);
    }

    [Fact]
    public void RemoveMembership_WhenLastTenantOwner_ThrowsBadRequestException()
    {
        var tenant = Tenant.Create(Guid.NewGuid(), "Acme Corp");
        var userId = "user-123";
        tenant.AddMembership(userId, "admin@acme.com", ["TenantOwner"]);

        var act = () => tenant.RemoveMembership(userId);

        act.Should().Throw<BadRequestException>()
            .WithMessage("*last Tenant Owner*");
    }

    [Fact]
    public void UpdateMembershipRoles_WhenRemovingOwnerRoleFromLastOwner_ThrowsBadRequestException()
    {
        var tenant = Tenant.Create(Guid.NewGuid(), "Acme Corp");
        var userId = "user-123";
        tenant.AddMembership(userId, "admin@acme.com", ["TenantOwner"]);

        var act = () => tenant.UpdateMembershipRoles(userId, ["Analyst"]);

        act.Should().Throw<BadRequestException>()
            .WithMessage("*last owner*");
    }

    [Fact]
    public void RemoveMembership_WhenNotFound_ThrowsNotFoundException()
    {
        var tenant = Tenant.Create(Guid.NewGuid(), "Acme Corp");

        var act = () => tenant.RemoveMembership("unknown-user");

        act.Should().Throw<NotFoundException>().WithMessage("*not found*");
    }
}
